using Jellyfin.Plugin.JuxHomepage.Lists;
using MediaBrowser.Common.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.JuxHomepage.Controllers;

/// <summary>
/// The routes of the imported lists, all restricted to administrators. A list file is sent as the raw body
/// of the request and read whole or refused; the server draws the id of a list, never the client.
/// Route: /JuxHomepage
/// </summary>
[ApiController]
[PrivateNoCache]
[Route("JuxHomepage")]
public class JuxHomepageListsController : ControllerBase
{
    private readonly ImportedListStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="JuxHomepageListsController"/> class.
    /// </summary>
    /// <param name="store">The imported lists.</param>
    public JuxHomepageListsController(ImportedListStore store)
    {
        _store = store;
    }

    /// <summary>Returns the imported lists, damaged ones included.</summary>
    /// <returns>One summary per list.</returns>
    [HttpGet("Lists")]
    [Authorize(Policy = Policies.RequiresElevation)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<IReadOnlyList<ImportedListSummary>> GetLists()
    {
        return Ok(_store.ReadAll().Select(entry => ImportedListSummary.From(entry.Id, entry.Read)).ToList().AsReadOnly());
    }

    /// <summary>Imports the list file sent as the body of the request.</summary>
    /// <param name="name">The name of the list; the name the file gives when omitted.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>201 with the new list; 400 with the reason a file was refused; 413 over the size limit; 500 when it could not be stored.</returns>
    [HttpPost("Lists")]
    [Authorize(Policy = Policies.RequiresElevation)]
    [RequestSizeLimit(ListCsvReader.MaxBytes)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<ImportedListSummary>> UploadList([FromQuery] string? name, CancellationToken cancellationToken)
    {
        var (source, document, refusal) = await ReadListAsync(cancellationToken).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        var list = _store.Create(CleanName(name) ?? document!.Name ?? string.Empty, source!, document!);
        return list is null
            ? StatusCode(StatusCodes.Status500InternalServerError, new ImportedListError("NotStored"))
            : StatusCode(StatusCodes.Status201Created, ImportedListSummary.From(list.Id, new(StoredReadStatus.Ok, list, false)));
    }

    /// <summary>
    /// Replaces the file of a list by the one sent as the body of the request; the list keeps its id, its
    /// name and its corrections.
    /// </summary>
    /// <param name="id">The list.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>200 with the list; 400 with the reason a file was refused; 404 for an unknown list; 413 over the size limit; 500 when it could not be stored.</returns>
    [HttpPut("Lists/{id}/Source")]
    [Authorize(Policy = Policies.RequiresElevation)]
    [RequestSizeLimit(ListCsvReader.MaxBytes)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<ImportedListSummary>> ReplaceListSource([FromRoute] Guid id, CancellationToken cancellationToken)
    {
        if (_store.Read(id).Status == StoredReadStatus.Missing)
        {
            return NotFound();
        }

        var (source, document, refusal) = await ReadListAsync(cancellationToken).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        var (outcome, list) = _store.ReplaceSource(id, source!, document!);
        return outcome switch
        {
            ListWriteOutcome.Written => Ok(ImportedListSummary.From(id, new(StoredReadStatus.Ok, list, false))),
            ListWriteOutcome.Missing => NotFound(),
            _ => StatusCode(StatusCodes.Status500InternalServerError, new ImportedListError("NotStored"))
        };
    }

    private static string? CleanName(string? name)
    {
        var cleaned = new string((name ?? string.Empty).Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (cleaned.Length > ListCsvReader.MaxTitleLength)
        {
            cleaned = cleaned[..ListCsvReader.MaxTitleLength].TrimEnd();
        }

        return cleaned.Length == 0 ? null : cleaned;
    }

    private async Task<(byte[]? Source, ImportedListDocument? Document, ActionResult? Refusal)> ReadListAsync(CancellationToken cancellationToken)
    {
        var source = await ReadBodyAsync(cancellationToken).ConfigureAwait(false);
        if (source is null)
        {
            return (null, null, TooLarge());
        }

        var read = ListCsvReader.Read(source);
        return read.Error switch
        {
            ListReadError.None => (source, read.Document, null),
            ListReadError.TooLarge => (null, null, TooLarge()),
            _ => (null, null, BadRequest(new ImportedListError(read.Error.ToString())))
        };
    }

    private ObjectResult TooLarge() =>
        StatusCode(StatusCodes.Status413PayloadTooLarge, new ImportedListError(nameof(ListReadError.TooLarge)));

    // The body is read up to the limit and no further, whatever length the request declares.
    private async Task<byte[]?> ReadBodyAsync(CancellationToken cancellationToken)
    {
        if (Request.ContentLength > ListCsvReader.MaxBytes)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        try
        {
            int read;
            while ((read = await Request.Body.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
            {
                if (buffer.Length + read > ListCsvReader.MaxBytes)
                {
                    return null;
                }

                buffer.Write(chunk, 0, read);
            }
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return null;
        }

        return buffer.ToArray();
    }
}

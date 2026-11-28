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
    private readonly ListMatchingService _matching;

    /// <summary>
    /// Initializes a new instance of the <see cref="JuxHomepageListsController"/> class.
    /// </summary>
    /// <param name="store">The imported lists.</param>
    /// <param name="matching">The matching of the lists to the library.</param>
    public JuxHomepageListsController(ImportedListStore store, ListMatchingService matching)
    {
        _store = store;
        _matching = matching;
    }

    /// <summary>
    /// Returns the matching report of a list: how many entries were found and how, and the entries not
    /// found, ambiguous, matched with a year one off or matched through TMDb.
    /// </summary>
    /// <param name="id">The list.</param>
    /// <returns>200 with the report; 404 for an unknown list.</returns>
    [HttpGet("Lists/{id}/Report")]
    [Authorize(Policy = Policies.RequiresElevation)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<ListReport> GetListReport([FromRoute] Guid id)
    {
        return _matching.GetReport(id) is { } report ? Ok(report) : NotFound();
    }

    /// <summary>Matches a list to the library again, in the background.</summary>
    /// <param name="id">The list.</param>
    /// <returns>202 once the matching is queued; 404 for an unknown list; 409 when the description of the list cannot be read.</returns>
    [HttpPost("Lists/{id}/Match")]
    [Authorize(Policy = Policies.RequiresElevation)]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public IActionResult MatchList([FromRoute] Guid id)
    {
        switch (_store.Read(id).Status)
        {
            case StoredReadStatus.Missing:
                return NotFound();
            case StoredReadStatus.Damaged:
                return Conflict(new ImportedListError(nameof(ListCorrectionOutcome.Damaged)));
            default:
                _matching.Queue(id);
                return Accepted();
        }
    }

    /// <summary>
    /// Saves the correction of one entry of a list (pin a library item, forbid any match, or remove the
    /// correction when the request names neither), then matches the list again.
    /// </summary>
    /// <param name="id">The list.</param>
    /// <param name="correction">The correction.</param>
    /// <returns>204 once saved; 400 for an unknown entry or library item; 404 for an unknown list; 409 when a stored file of the list is damaged; 500 when it could not be stored.</returns>
    [HttpPut("Lists/{id}/Corrections")]
    [Authorize(Policy = Policies.RequiresElevation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public ActionResult SetListCorrection([FromRoute] Guid id, [FromBody] ListCorrectionRequest correction)
    {
        var outcome = _matching.SetCorrection(id, correction);
        return outcome switch
        {
            ListCorrectionOutcome.Saved => NoContent(),
            ListCorrectionOutcome.UnknownList => NotFound(),
            ListCorrectionOutcome.Damaged => Conflict(new ImportedListError(outcome.ToString())),
            ListCorrectionOutcome.NotStored => StatusCode(StatusCodes.Status500InternalServerError, new ImportedListError(outcome.ToString())),
            _ => BadRequest(new ImportedListError(outcome.ToString()))
        };
    }

    /// <summary>
    /// Deletes a list. Its collection is deleted from Jellyfin when asked, the container only: the movies
    /// and series it holds stay in the library. Otherwise the collection stays in Jellyfin as any other
    /// one. The files of the list are kept for a while, so a configuration restored meanwhile finds its list.
    /// </summary>
    /// <param name="id">The list.</param>
    /// <param name="deleteCollection">Whether the collection of the list is deleted too.</param>
    /// <param name="collections">The collections of the lists.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>204 once deleted; 404 for an unknown list; 409 when the collection was not one this route may delete; 500 when the deletion could not be stored.</returns>
    [HttpDelete("Lists/{id}")]
    [Authorize(Policy = Policies.RequiresElevation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> DeleteList(
        [FromRoute] Guid id,
        [FromQuery] bool deleteCollection,
        [FromServices] ListCollectionService collections,
        CancellationToken cancellationToken)
    {
        if (_store.Read(id).Status == StoredReadStatus.Missing || _store.IsDeleted(id))
        {
            return NotFound();
        }

        if (!deleteCollection)
        {
            collections.Detach(id);
        }
        else if (await collections.DeleteCollectionAsync(id, cancellationToken).ConfigureAwait(false) == ListCollectionRemoval.Refused)
        {
            return Conflict(new ImportedListError(nameof(ListCollectionRemoval.Refused)));
        }

        return _store.MarkDeleted(id)
            ? NoContent()
            : StatusCode(StatusCodes.Status500InternalServerError, new ImportedListError("NotStored"));
    }

    /// <summary>Sends back the file of a list, byte for byte as it was sent.</summary>
    /// <param name="id">The list.</param>
    /// <returns>200 with the file; 404 for an unknown list or a file that cannot be read.</returns>
    [HttpGet("Lists/{id}/Source")]
    [Authorize(Policy = Policies.RequiresElevation)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult GetListSource([FromRoute] Guid id)
    {
        return _store.ReadSource(id) is { } source ? File(source, "text/csv", id.ToString("N") + ".csv") : NotFound();
    }

    /// <summary>
    /// Removes every correction of a list, then matches it again: the way out for a list whose corrections
    /// can no longer be read.
    /// </summary>
    /// <param name="id">The list.</param>
    /// <returns>204 once removed; 404 for an unknown list.</returns>
    [HttpDelete("Lists/{id}/Corrections")]
    [Authorize(Policy = Policies.RequiresElevation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult ResetListCorrections([FromRoute] Guid id)
    {
        if (!_store.ResetCorrections(id))
        {
            return NotFound();
        }

        _matching.Queue(id);
        return NoContent();
    }

    /// <summary>Returns the imported lists, damaged ones included, each with the figures of its matching.</summary>
    /// <returns>One summary per list.</returns>
    [HttpGet("Lists")]
    [Authorize(Policy = Policies.RequiresElevation)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<IReadOnlyList<ImportedListSummary>> GetLists()
    {
        return Ok(_store.ReadAll()
            .Select(entry => ImportedListSummary.From(entry.Id, entry.Read) with { Matching = _matching.GetReport(entry.Id)?.Summarize() })
            .ToList()
            .AsReadOnly());
    }

    /// <summary>Imports the list file sent as the body of the request.</summary>
    /// <param name="name">The name of the list; the name the file gives when omitted.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>201 with the new list; 400 with the reason a file was refused; 409 when the server already keeps as many lists as it may; 413 over the size limit; 500 when it could not be stored.</returns>
    [HttpPost("Lists")]
    [Authorize(Policy = Policies.RequiresElevation)]
    [RequestSizeLimit(ListCsvReader.MaxBytes)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<ImportedListSummary>> UploadList([FromQuery] string? name, CancellationToken cancellationToken)
    {
        if (_store.ReadAll().Count >= ImportedListStore.MaxLists)
        {
            return Conflict(new ImportedListError("TooManyLists"));
        }

        var (source, document, refusal) = await ReadListAsync(cancellationToken).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        var list = _store.Create(CleanName(name) ?? document!.Name ?? string.Empty, source!, document!);
        if (list is null)
        {
            return StatusCode(StatusCodes.Status500InternalServerError, new ImportedListError("NotStored"));
        }

        _matching.Queue(list.Id);
        return StatusCode(StatusCodes.Status201Created, ImportedListSummary.From(list.Id, new(StoredReadStatus.Ok, list, false)));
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
        switch (outcome)
        {
            case ListWriteOutcome.Written:
                _matching.Queue(id);
                return Ok(ImportedListSummary.From(id, new(StoredReadStatus.Ok, list, false)));
            case ListWriteOutcome.Missing:
                return NotFound();
            default:
                return StatusCode(StatusCodes.Status500InternalServerError, new ImportedListError("NotStored"));
        }
    }

    private static string? CleanName(string? name)
    {
        var cleaned = ListCsvReader.Cut(name ?? string.Empty);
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

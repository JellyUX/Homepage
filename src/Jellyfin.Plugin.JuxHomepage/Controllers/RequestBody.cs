using Microsoft.AspNetCore.Http;

namespace Jellyfin.Plugin.JuxHomepage.Controllers;

/// <summary>Reads the raw body of a request that sends a file.</summary>
internal static class RequestBody
{
    /// <summary>
    /// Reads the body up to a limit and no further, whatever length the request declares.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="maxBytes">The largest body read.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The bytes, or null when the body is larger than <paramref name="maxBytes"/>.</returns>
    public static async Task<byte[]?> ReadAsync(HttpRequest request, int maxBytes, CancellationToken cancellationToken)
    {
        if (request.ContentLength > maxBytes)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        try
        {
            int read;
            while ((read = await request.Body.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
            {
                if (buffer.Length + read > maxBytes)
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

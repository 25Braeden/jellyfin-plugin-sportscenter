using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.SportsHub.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SportsHub.Api;

/// <summary>
/// Passes an opened stream on to Jellyfin. The connection that proved the channel works is the one that plays, so
/// trying a channel costs no second connection.
/// </summary>
internal static class StreamRelay
{
    /// <summary>
    /// Answers a request with a stream.
    /// </summary>
    /// <param name="response">The response.</param>
    /// <param name="stream">The stream.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public static async Task<ActionResult> SendAsync(HttpResponse response, OpenedSource stream, CancellationToken cancellationToken)
    {
        if (stream.PlaylistAddress is { } address)
        {
            // Not Redirect(): ASP.NET logs the address it redirects to.
            response.Headers.Location = address;
            return new StatusCodeResult(StatusCodes.Status302Found);
        }

        response.StatusCode = StatusCodes.Status200OK;
        response.ContentType = "video/mp2t";
        response.HttpContext.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
        try
        {
            await stream.CopyToAsync(response.Body, long.MaxValue, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or HttpRequestException)
        {
            // The viewer left, or the provider hung up. Either way the stream is over.
        }

        return new EmptyResult();
    }
}

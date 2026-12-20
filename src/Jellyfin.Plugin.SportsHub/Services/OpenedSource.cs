using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using SportsHub.Core;

namespace Jellyfin.Plugin.SportsHub.Services;

/// <summary>
/// A provider's stream that has sent its first data.
/// </summary>
public sealed class OpenedSource : IDisposable
{
    private readonly HttpResponseMessage _response;
    private readonly Stream _body;
    private readonly ReadOnlyMemory<byte> _first;

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenedSource"/> class.
    /// </summary>
    /// <param name="airing">The airing it shows.</param>
    /// <param name="response">The response.</param>
    /// <param name="body">Its body.</param>
    /// <param name="first">What was read of it already.</param>
    /// <param name="startSeconds">How long that took.</param>
    internal OpenedSource(GuideProgram airing, HttpResponseMessage response, Stream body, ReadOnlyMemory<byte> first, double startSeconds)
    {
        Airing = airing;
        _response = response;
        _body = body;
        _first = first;
        StartSeconds = startSeconds;
    }

    /// <summary>Gets the airing it shows.</summary>
    public GuideProgram Airing { get; }

    /// <summary>Gets how long the first data took.</summary>
    public double StartSeconds { get; }

    /// <summary>
    /// Gets the address to send the player to instead, when the stream is a playlist (HLS) whose links only work
    /// from where it was read.
    /// </summary>
    public string? PlaylistAddress
        => _first.Span.StartsWith("#EXTM3U"u8) || _response.Content.Headers.ContentType?.MediaType?.Contains("mpegurl", StringComparison.OrdinalIgnoreCase) == true
            ? _response.RequestMessage?.RequestUri?.AbsoluteUri
            : null;

    /// <summary>
    /// Copies the stream until it ends or is canceled.
    /// </summary>
    /// <param name="output">Where to.</param>
    /// <param name="maxBytes">When to stop.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task CopyToAsync(Stream output, long maxBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(output);
        await output.WriteAsync(_first, cancellationToken).ConfigureAwait(false);
        var total = (long)_first.Length;
        var buffer = new byte[81920];
        while (total < maxBytes)
        {
            var read = await _body.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                return;
            }

            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            total += read;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _body.Dispose();
        _response.Dispose();
    }
}

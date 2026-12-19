using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.MediaEncoding;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SportsHub.Services;

/// <summary>
/// Streams a "no game on this channel right now" picture as live MPEG-TS video, made with Jellyfin's own
/// ffmpeg, so an empty league channel plays a message instead of failing.
/// </summary>
public sealed class SlateVideo : IDisposable
{
    /// <summary>The longest a slate stream runs before it ends by itself.</summary>
    public static readonly TimeSpan MaxLength = TimeSpan.FromHours(4);

    private readonly IMediaEncoder _encoder;
    private readonly IApplicationPaths _paths;
    private readonly ILogger<SlateVideo> _logger;
    private readonly SemaphoreSlim _writing = new(1, 1);

    /// <summary>
    /// Initializes a new instance of the <see cref="SlateVideo"/> class.
    /// </summary>
    /// <param name="encoder">Jellyfin's media encoder, for the ffmpeg path.</param>
    /// <param name="paths">Application paths, for a place to keep the picture.</param>
    /// <param name="logger">The logger.</param>
    public SlateVideo(IMediaEncoder encoder, IApplicationPaths paths, ILogger<SlateVideo> logger)
    {
        _encoder = encoder;
        _paths = paths;
        _logger = logger;
    }

    /// <summary>
    /// Writes the slate video to a stream until the caller goes away or <see cref="MaxLength"/> passes.
    /// </summary>
    /// <param name="output">Where to write the video.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away.</param>
    /// <returns>A task that ends when the stream ends.</returns>
    public async Task CopyToAsync(Stream output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(output);
        var picture = await EnsurePictureAsync(cancellationToken).ConfigureAwait(false);
        var start = new ProcessStartInfo(_encoder.EncoderPath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = false,
            RedirectStandardInput = false,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var arg in new[]
        {
            "-hide_banner", "-loglevel", "error", "-nostdin",
            "-re", "-loop", "1", "-framerate", "25", "-i", picture,
            "-f", "lavfi", "-i", "anullsrc=channel_layout=stereo:sample_rate=48000",
            "-t", ((int)MaxLength.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture),
            "-map", "0:v", "-map", "1:a",
            "-c:v", "libx264", "-preset", "veryfast", "-tune", "stillimage", "-pix_fmt", "yuv420p", "-r", "25", "-g", "50", "-b:v", "600k",
            "-c:a", "aac", "-b:a", "64k",
            "-f", "mpegts", "pipe:1",
        })
        {
            start.ArgumentList.Add(arg);
        }

        using var process = new Process { StartInfo = start };
        process.Start();
        try
        {
            await process.StandardOutput.BaseStream.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException)
        {
            // The viewer left or switched channel.
        }
        finally
        {
            if (!process.HasExited)
            {
                try
                {
                    process.Kill(true);
                }
                catch (InvalidOperationException)
                {
                    // It ended on its own.
                }
            }
        }
    }

    /// <inheritdoc />
    public void Dispose() => _writing.Dispose();

    private async Task<string> EnsurePictureAsync(CancellationToken cancellationToken)
    {
        var folder = Path.Combine(_paths.CachePath, "sportshub");
        var path = Path.Combine(folder, "slate-" + typeof(SlateVideo).Assembly.GetName().Version + ".png");
        if (File.Exists(path))
        {
            return path;
        }

        await _writing.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(folder);
                var resource = typeof(SlateVideo).Assembly.GetManifestResourceStream(typeof(Plugin).Namespace + ".Web.slate.png")
                    ?? throw new InvalidOperationException("The slate picture is missing from the plugin.");
                var temp = path + ".tmp";
                await using (resource.ConfigureAwait(false))
                {
                    var file = File.Create(temp);
                    await using (file.ConfigureAwait(false))
                    {
                        await resource.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
                    }
                }

                File.Move(temp, path, true);
                _logger.LogInformation("Sports Hub: wrote the empty-channel picture to {Path}", path);
            }

            return path;
        }
        finally
        {
            _writing.Release();
        }
    }
}

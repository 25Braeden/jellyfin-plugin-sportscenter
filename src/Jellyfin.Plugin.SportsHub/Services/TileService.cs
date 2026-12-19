using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Configuration;
using Microsoft.Extensions.Logging;
using SportsHub.Core;

namespace Jellyfin.Plugin.SportsHub.Services;

/// <summary>
/// Keeps the pictures of the Live Sports library in Jellyfin's cache folder. A picture's file name changes with
/// what it shows, so apps load a new one when the score changes.
/// </summary>
public sealed class TileService : IDisposable
{
    private const int MaxLogoBytes = 4 * 1024 * 1024;
    private static readonly TimeSpan _keep = TimeSpan.FromDays(2);
    private static readonly TimeSpan _retryLogo = TimeSpan.FromMinutes(10);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<TileService> _logger;
    private readonly string _tiles;
    private readonly string _logos;
    private readonly SemaphoreSlim _drawing = new(4, 4);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _failedLogos = new(StringComparer.Ordinal);
    private DateTimeOffset _cleaned;

    /// <summary>
    /// Initializes a new instance of the <see cref="TileService"/> class.
    /// </summary>
    /// <param name="httpClientFactory">Instance of the <see cref="IHttpClientFactory"/> interface.</param>
    /// <param name="paths">Application paths, for the cache folder.</param>
    /// <param name="logger">The logger.</param>
    public TileService(IHttpClientFactory httpClientFactory, IApplicationPaths paths, ILogger<TileService> logger)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        _tiles = Path.Combine(paths.CachePath, "sportshub", "tiles");
        _logos = Path.Combine(paths.CachePath, "sportshub", "logos");
    }

    /// <summary>
    /// Gets a game's picture, drawing it when needed.
    /// </summary>
    /// <param name="game">The game.</param>
    /// <param name="zone">The time zone for start times.</param>
    /// <param name="now">The current time.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file, or <c>null</c> when it could not be made.</returns>
    public Task<string?> GameAsync(ScheduledGame game, TimeZoneInfo zone, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(game);
        var text = TileText.For(game, zone, now);
        return EnsureAsync(
            "game-" + game.League.Slug() + "-",
            string.Join('|', game.Id, text, game.Away.Color, game.Home.Color, game.Away.LogoUrl, game.Home.LogoUrl),
            async () =>
            {
                var away = await LogoAsync(game.Away.LogoUrl, cancellationToken).ConfigureAwait(false);
                var home = await LogoAsync(game.Home.LogoUrl, cancellationToken).ConfigureAwait(false);
                return (TileRenderer.Game(text, game, away, home), Complete(game.Away.LogoUrl, away) && Complete(game.Home.LogoUrl, home));
            },
            cancellationToken);
    }

    /// <summary>
    /// Gets a folder's picture, drawing it when needed.
    /// </summary>
    /// <param name="symbol">What it shows.</param>
    /// <param name="name">The folder's name.</param>
    /// <param name="logoUrl">The logo, for <see cref="TileSymbol.Logo"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file, or <c>null</c> when it could not be made.</returns>
    public Task<string?> FolderAsync(TileSymbol symbol, string name, string? logoUrl, CancellationToken cancellationToken)
        => EnsureAsync(
            "folder-",
            string.Join('|', symbol, name, logoUrl),
            async () =>
            {
                var logo = await LogoAsync(logoUrl, cancellationToken).ConfigureAwait(false);
                return (TileRenderer.Folder(symbol, name, logo), Complete(logoUrl, logo));
            },
            cancellationToken);

    /// <inheritdoc />
    public void Dispose() => _drawing.Dispose();

    private static bool Complete(string? url, byte[]? logo) => string.IsNullOrEmpty(url) || logo is not null;

    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..20];

    private static async Task WriteAsync(string path, byte[] content, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        await File.WriteAllBytesAsync(temp, content, cancellationToken).ConfigureAwait(false);
        File.Move(temp, path, true);
    }

    private async Task<string?> EnsureAsync(string prefix, string key, Func<Task<(byte[] Png, bool Complete)>> draw, CancellationToken cancellationToken)
    {
        var name = prefix + Hash(TileRenderer.Version + "|" + key);
        var path = Path.Combine(_tiles, name + ".png");
        if (File.Exists(path))
        {
            return path;
        }

        await _drawing.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (File.Exists(path))
            {
                return path;
            }

            Clean();
            var (png, complete) = await draw().ConfigureAwait(false);

            // A picture whose logo did not load gets its own name, so a full one replaces it later.
            var target = complete ? path : Path.Combine(_tiles, name + "-nologo.png");
            await WriteAsync(target, png, cancellationToken).ConfigureAwait(false);
            return target;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or TypeInitializationException or DllNotFoundException)
        {
            _logger.LogWarning(ex, "Sports Hub: could not make a Live Sports picture");
            return null;
        }
        finally
        {
            _drawing.Release();
        }
    }

    private async Task<byte[]?> LogoAsync(string? url, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            return null;
        }

        var path = Path.Combine(_logos, Hash(url!));
        if (File.Exists(path))
        {
            return await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        }

        if (_failedLogos.TryGetValue(path, out var failed) && DateTimeOffset.UtcNow - failed < _retryLogo)
        {
            return null;
        }

        try
        {
            using var client = _httpClientFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(6);
            client.MaxResponseContentBufferSize = MaxLogoBytes;
            var logo = await client.GetByteArrayAsync(uri, cancellationToken).ConfigureAwait(false);
            await WriteAsync(path, logo, cancellationToken).ConfigureAwait(false);
            return logo;
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            _failedLogos[path] = DateTimeOffset.UtcNow;
            _logger.LogDebug("Sports Hub: could not load a team logo: {Error}", ex.Message);
            return null;
        }
    }

    private void Clean()
    {
        var now = DateTimeOffset.UtcNow;
        if (now - _cleaned < TimeSpan.FromHours(6) || !Directory.Exists(_tiles))
        {
            return;
        }

        _cleaned = now;
        foreach (var file in Directory.EnumerateFiles(_tiles, "game-*"))
        {
            if (now - File.GetLastWriteTimeUtc(file) > _keep)
            {
                File.Delete(file);
            }
        }
    }
}

using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;
using SportsHub.Core;

namespace Jellyfin.Plugin.SportsHub.Services;

/// <summary>
/// Adds Sports Hub's script to the Jellyfin web app's start page while it is being sent, which puts the sports
/// design inside the web app and the official phone apps (they load the web app from the server). The web app's
/// files stay untouched: Jellyfin usually may not write to them, and an update would replace them.
/// </summary>
public sealed class WebClientFilter : IStartupFilter
{
    private static readonly string _scriptVersion = ScriptVersion();

    private readonly IServerConfigurationManager _config;
    private readonly ILogger<WebClientFilter> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="WebClientFilter"/> class.
    /// </summary>
    /// <param name="config">Instance of the <see cref="IServerConfigurationManager"/> interface.</param>
    /// <param name="logger">The logger.</param>
    public WebClientFilter(IServerConfigurationManager config, ILogger<WebClientFilter> logger)
    {
        _config = config;
        _logger = logger;
    }

    /// <inheritdoc />
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
    {
        ArgumentNullException.ThrowIfNull(next);
        return app =>
        {
            app.Use(InvokeAsync);
            next(app);
        };
    }

    /// <summary>
    /// Opens the embedded script.
    /// </summary>
    /// <returns>The script.</returns>
    internal static Stream OpenScript()
        => typeof(WebClientFilter).Assembly.GetManifestResourceStream(typeof(Plugin).Namespace + ".Web.client.js")
            ?? throw new InvalidOperationException("The web client script is missing from the plugin.");

    /// <summary>
    /// Gets whether a request asks for the web app's start page.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="baseUrl">Jellyfin's configured base URL.</param>
    /// <returns>Whether it does.</returns>
    internal static bool IsStartPage(HttpRequest request, string? baseUrl)
    {
        if (!HttpMethods.IsGet(request.Method))
        {
            return false;
        }

        var web = (baseUrl ?? string.Empty).TrimEnd('/') + "/web/";
        var path = request.Path.Value;
        return string.Equals(path, web, StringComparison.OrdinalIgnoreCase)
            || string.Equals(path, web + "index.html", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Runs the rest of the pipeline and adds the script to the page it returns.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="next">The rest of the pipeline.</param>
    /// <returns>A task.</returns>
    internal async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        if (!(Plugin.Instance?.Configuration.ShowInWebClient ?? true) || !IsStartPage(context.Request, _config.GetNetworkConfiguration().BaseUrl))
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        // Ask for the whole page, uncompressed: "not modified" or a part of it could not be changed.
        foreach (var header in new[] { HeaderNames.AcceptEncoding, HeaderNames.IfNoneMatch, HeaderNames.IfModifiedSince, HeaderNames.Range, HeaderNames.IfRange })
        {
            context.Request.Headers.Remove(header);
        }

        var response = context.Response;
        var original = response.Body;
        using var buffer = new MemoryStream();
        response.Body = buffer;
        try
        {
            await next(context).ConfigureAwait(false);
        }
        finally
        {
            response.Body = original;
        }

        var body = buffer.ToArray();
        if (response.StatusCode == StatusCodes.Status200OK
            && response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true
            && !response.Headers.ContainsKey(HeaderNames.ContentEncoding)
            && !response.HasStarted)
        {
            var page = WebClientScript.Add(Encoding.UTF8.GetString(body), "../SportsHub/Web/client.js?v=" + _scriptVersion);
            body = Encoding.UTF8.GetBytes(page);
            response.ContentLength = body.Length;

            // These describe the file, not this page.
            response.Headers.Remove(HeaderNames.ETag);
            response.Headers.Remove(HeaderNames.LastModified);
            response.Headers.Remove(HeaderNames.AcceptRanges);
            _logger.LogDebug("Sports Hub: added the sports design to the web app's start page");
        }

        if (body.Length > 0)
        {
            await original.WriteAsync(body, context.RequestAborted).ConfigureAwait(false);
        }
    }

    private static string ScriptVersion()
    {
        using var script = OpenScript();
        return Convert.ToHexStringLower(SHA256.HashData(script))[..12].ToString(CultureInfo.InvariantCulture);
    }
}

using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Jellyfin.Plugin.SportsHub.Services;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller.Configuration;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.SportsHub.Tests;

public class WebClientFilterTests
{
    private const string Page = "<html><head></head><body>é</body></html>";

    [Theory]
    [InlineData("", "/web/", true)]
    [InlineData("", "/web/index.html", true)]
    [InlineData("/jf", "/jf/web/", true)]
    [InlineData("/jf", "/web/", false)]
    [InlineData("", "/web/main.jellyfin.bundle.js", false)]
    [InlineData("", "/SportsHub/Web/", false)]
    public async Task Only_the_start_page_gets_the_script(string baseUrl, string path, bool expected)
    {
        var (context, body) = await Run(baseUrl, path, "GET", 200, "text/html");
        Assert.Equal(expected, body.Contains("SportsHub/Web/client.js", StringComparison.Ordinal));
        Assert.Contains("é", body, StringComparison.Ordinal);
        Assert.Equal(Encoding.UTF8.GetByteCount(body), context.Response.ContentLength);
        Assert.Equal(!expected, context.Response.Headers.ContainsKey("ETag"));
    }

    [Theory]
    [InlineData("POST", 200, "text/html")]
    [InlineData("GET", 503, "text/html")]
    [InlineData("GET", 200, "application/json")]
    public async Task Other_answers_pass_through_unchanged(string method, int status, string type)
    {
        var (context, body) = await Run(string.Empty, "/web/", method, status, type);
        Assert.Equal(Page, body);
        Assert.Equal(status, context.Response.StatusCode);
    }

    [Fact]
    public async Task Asks_for_the_whole_page_uncompressed()
    {
        var (context, _) = await Run(string.Empty, "/web/", "GET", 200, "text/html");
        Assert.False(context.Request.Headers.ContainsKey("If-None-Match"));
        Assert.False(context.Request.Headers.ContainsKey("Accept-Encoding"));
    }

    private static async Task<(HttpContext Context, string Body)> Run(string baseUrl, string path, string method, int status, string type)
    {
        var config = new Mock<IServerConfigurationManager>();
        config.Setup(c => c.GetConfiguration("network")).Returns(new NetworkConfiguration { BaseUrl = baseUrl });
        var context = new DefaultHttpContext();
        using var output = new MemoryStream();
        context.Response.Body = output;
        context.Request.Method = method;
        context.Request.Path = path;
        context.Request.Headers.IfNoneMatch = "\"1\"";
        context.Request.Headers.AcceptEncoding = "gzip";
        await new WebClientFilter(config.Object, NullLogger<WebClientFilter>.Instance).InvokeAsync(context, async c =>
        {
            var bytes = Encoding.UTF8.GetBytes(Page);
            c.Response.StatusCode = status;
            c.Response.ContentType = type;
            c.Response.ContentLength = bytes.Length;
            c.Response.Headers.ETag = "\"1\"";
            await c.Response.Body.WriteAsync(bytes);
        });
        return (context, Encoding.UTF8.GetString(output.ToArray()));
    }
}

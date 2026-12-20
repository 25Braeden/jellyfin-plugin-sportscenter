using System;
using System.Linq;
using System.Net;
using MediaBrowser.Controller;
using Microsoft.AspNetCore.Http;

namespace Jellyfin.Plugin.SportsHub.Api;

/// <summary>
/// Links that only Jellyfin itself may open.
/// </summary>
internal static class LocalRequests
{
    // X-Original-* is what ASP.NET leaves behind after reading X-Forwarded-* from a known proxy.
    private static readonly string[] _proxyHeaders =
    [
        "X-Forwarded-For", "X-Forwarded-Host", "X-Forwarded-Proto", "X-Real-IP", "Forwarded", "X-Original-For",
        "X-Original-Host", "X-Original-Proto", "CF-Connecting-IP",
    ];

    /// <summary>
    /// Gets the address Jellyfin reaches itself at.
    /// </summary>
    /// <param name="appHost">The server.</param>
    /// <returns>The address, without a slash at the end.</returns>
    public static string BaseUrl(IServerApplicationHost appHost) => appHost.GetApiUrlForLocalAccess(IPAddress.Loopback, false).TrimEnd('/');

    /// <summary>
    /// Gets whether a request comes from this machine (Jellyfin fetching a stream).
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>Whether the caller is local.</returns>
    public static bool IsFromThisServer(HttpContext context)
    {
        var remote = context.Connection.RemoteIpAddress;
        if (remote is null)
        {
            return false;
        }

        if (remote.IsIPv4MappedToIPv6)
        {
            remote = remote.MapToIPv4();
        }

        var local = context.Connection.LocalIpAddress;
        return IPAddress.IsLoopback(remote) || remote.Equals(local is { IsIPv4MappedToIPv6: true } ? local.MapToIPv4() : local);
    }

    /// <summary>
    /// Gets whether a request came through a proxy, such as one on this machine.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>Whether it did.</returns>
    public static bool IsForwarded(HttpContext context) => _proxyHeaders.Any(context.Request.Headers.ContainsKey);
}

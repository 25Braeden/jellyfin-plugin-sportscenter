using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Jellyfin.Plugin.SportsHub.Services;

/// <summary>
/// Signs the internal stream links of Live Sports games. A ticket names one game item and one channel, works for a few
/// minutes and stops working when Jellyfin restarts.
/// </summary>
public sealed class StreamTickets
{
    /// <summary>How long a ticket works. Jellyfin reuses a media source for five minutes (ChannelManager.cs, v12.2).</summary>
    internal static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);
    private readonly TimeProvider _time;

    /// <summary>
    /// Initializes a new instance of the <see cref="StreamTickets"/> class.
    /// </summary>
    public StreamTickets()
        : this(TimeProvider.System)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="StreamTickets"/> class.
    /// </summary>
    /// <param name="time">The clock.</param>
    internal StreamTickets(TimeProvider time)
    {
        _time = time;
    }

    /// <summary>
    /// Makes a ticket.
    /// </summary>
    /// <param name="externalId">The game item's external id.</param>
    /// <param name="channelId">The channel to play.</param>
    /// <returns>The ticket, safe to use in a URL.</returns>
    public string Create(string externalId, string channelId)
    {
        var expires = (_time.GetUtcNow() + Lifetime).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var payload = Encoding.UTF8.GetBytes(expires + "\n" + channelId + "\n" + externalId);
        return Encode(payload) + "." + Encode(HMACSHA256.HashData(_key, payload));
    }

    /// <summary>
    /// Reads a ticket.
    /// </summary>
    /// <param name="ticket">The ticket.</param>
    /// <returns>What it names, or <c>null</c> if it is forged, damaged or too old.</returns>
    public (string ExternalId, string ChannelId)? Read(string? ticket)
    {
        var parts = ticket?.Split('.');
        if (parts is not { Length: 2 } || Decode(parts[0]) is not { } payload || Decode(parts[1]) is not { } signature
            || !CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(_key, payload), signature))
        {
            return null;
        }

        var fields = Encoding.UTF8.GetString(payload).Split('\n', 3);
        return long.Parse(fields[0], CultureInfo.InvariantCulture) >= _time.GetUtcNow().ToUnixTimeSeconds()
            ? (fields[2], fields[1])
            : null;
    }

    private static string Encode(byte[] value) => Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[]? Decode(string value)
    {
        try
        {
            return Convert.FromBase64String(value.Replace('-', '+').Replace('_', '/').PadRight((value.Length + 3) / 4 * 4, '='));
        }
        catch (FormatException)
        {
            return null;
        }
    }
}

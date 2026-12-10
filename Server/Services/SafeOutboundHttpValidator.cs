using System.Net;
using System.Net.Sockets;

namespace Zepwire.Server.Services;

/// <summary>
/// Prevents Server-Side Request Forgery (SSRF) and DNS rebinding on outbound HTTP calls
/// (webhooks, alert HTTP callbacks, MDM package metadata fetches).
/// </summary>
public static class SafeOutboundHttpValidator
{
    private static readonly HashSet<string> BlockedHostnames = new(StringComparer.OrdinalIgnoreCase)
    {
        "localhost",
        "localhost.localdomain",
        "ip6-localhost",
        "ip6-loopback",
        "metadata",
        "metadata.google.internal",
        "metadata.goog",
        "instance-data"
    };

    public static async Task<(bool IsValid, string? Error, Uri? ValidatedUri)> ValidateUrlAsync(
        string? url,
        bool requireHttps = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return (false, "URL is required.", null);
        }

        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
        {
            return (false, "Invalid absolute URL.", null);
        }

        if (requireHttps)
        {
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                return (false, "Only HTTPS URLs are permitted.", null);
            }
        }
        else if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase))
        {
            return (false, "Only HTTP and HTTPS URLs are permitted.", null);
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            return (false, "URL userinfo credentials are not permitted.", null);
        }

        var host = uri.DnsSafeHost?.Trim().TrimEnd('.') ?? string.Empty;
        if (string.IsNullOrWhiteSpace(host))
        {
            return (false, "URL host is required.", null);
        }

        if (IsBlockedHostname(host))
        {
            return (false, "Outbound requests to local or internal metadata hosts are forbidden.", null);
        }

        if (IPAddress.TryParse(host, out var literalIp))
        {
            if (IsBlockedIpAddress(literalIp))
            {
                return (false, "Outbound requests to loopback, private, link-local, or reserved IP ranges are forbidden.", null);
            }
            return (true, null, uri);
        }

        IPAddress[] addresses;
        try
        {
            addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
        }
        catch (Exception)
        {
            return (false, "Unable to resolve outbound URL hostname.", null);
        }

        if (addresses == null || addresses.Length == 0)
        {
            return (false, "Outbound URL hostname did not resolve to any IP address.", null);
        }

        foreach (var addr in addresses)
        {
            if (IsBlockedIpAddress(addr))
            {
                return (false, "Outbound URL resolves to a forbidden private, loopback, or link-local IP address.", null);
            }
        }

        return (true, null, uri);
    }

    public static SocketsHttpHandler CreateSafeSocketsHttpHandler(TimeSpan? connectTimeout = null)
    {
        return new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            AutomaticDecompression = DecompressionMethods.None,
            ConnectTimeout = connectTimeout ?? TimeSpan.FromSeconds(10),
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            ConnectCallback = async (context, cancellationToken) =>
            {
                var host = context.DnsEndPoint.Host?.Trim().TrimEnd('.') ?? string.Empty;
                if (string.IsNullOrWhiteSpace(host) || IsBlockedHostname(host))
                {
                    throw new HttpRequestException($"Blocked outbound connection to forbidden host '{host}'.");
                }

                IPAddress[] candidateIps;
                if (IPAddress.TryParse(host, out var parsedIp))
                {
                    candidateIps = [parsedIp];
                }
                else
                {
                    candidateIps = await Dns.GetHostAddressesAsync(host, cancellationToken);
                }

                if (candidateIps == null || candidateIps.Length == 0)
                {
                    throw new HttpRequestException($"Host '{host}' resolved to no IP addresses.");
                }

                foreach (var ip in candidateIps)
                {
                    if (IsBlockedIpAddress(ip))
                    {
                        throw new HttpRequestException($"Blocked outbound connection to disallowed IP '{ip}' for host '{host}'.");
                    }
                }

                Exception? lastEx = null;
                foreach (var safeIp in candidateIps)
                {
                    var socket = new Socket(safeIp.AddressFamily, SocketType.Stream, ProtocolType.Tcp)
                    {
                        NoDelay = true
                    };
                    try
                    {
                        await socket.ConnectAsync(new IPEndPoint(safeIp, context.DnsEndPoint.Port), cancellationToken);
                        return new NetworkStream(socket, ownsSocket: true);
                    }
                    catch (Exception ex)
                    {
                        socket.Dispose();
                        lastEx = ex;
                    }
                }

                throw lastEx ?? new HttpRequestException($"Unable to connect to '{host}'.");
            }
        };
    }

    public static HttpClient CreateSafeHttpClient(TimeSpan? timeout = null)
    {
        var handler = CreateSafeSocketsHttpHandler();
        return new HttpClient(handler, disposeHandler: true)
        {
            Timeout = timeout ?? TimeSpan.FromSeconds(15)
        };
    }

    public static bool IsBlockedHostname(string host)
    {
        if (BlockedHostnames.Contains(host))
        {
            return true;
        }

        if (host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".home.arpa", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    public static bool IsBlockedIpAddress(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6)
        {
            ip = ip.MapToIPv4();
        }

        if (IPAddress.IsLoopback(ip) ||
            ip.Equals(IPAddress.Any) ||
            ip.Equals(IPAddress.Broadcast) ||
            ip.Equals(IPAddress.IPv6Any) ||
            ip.Equals(IPAddress.IPv6Loopback) ||
            ip.Equals(IPAddress.IPv6None))
        {
            return true;
        }

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = ip.GetAddressBytes();
            // 0.0.0.0/8 (Current network / unspecified)
            if (b[0] == 0) return true;
            // 10.0.0.0/8 (RFC1918)
            if (b[0] == 10) return true;
            // 100.64.0.0/10 (CGNAT / Shared Address Space / Alibaba IMDS)
            if (b[0] == 100 && (b[1] & 0xC0) == 64) return true;
            // 127.0.0.0/8 (Loopback)
            if (b[0] == 127) return true;
            // 169.254.0.0/16 (Link-local / Cloud IMDS 169.254.169.254)
            if (b[0] == 169 && b[1] == 254) return true;
            // 172.16.0.0/12 (RFC1918)
            if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return true;
            // 192.0.0.0/24 (IETF Protocol Assignments)
            if (b[0] == 192 && b[1] == 0 && b[2] == 0) return true;
            // 192.0.2.0/24 (TEST-NET-1)
            if (b[0] == 192 && b[1] == 0 && b[2] == 2) return true;
            // 192.168.0.0/16 (RFC1918)
            if (b[0] == 192 && b[1] == 168) return true;
            // 198.18.0.0/15 (Benchmarking)
            if (b[0] == 198 && (b[1] == 18 || b[1] == 19)) return true;
            // 198.51.100.0/24 (TEST-NET-2)
            if (b[0] == 198 && b[1] == 51 && b[2] == 100) return true;
            // 203.0.113.0/24 (TEST-NET-3)
            if (b[0] == 203 && b[1] == 0 && b[2] == 113) return true;
            // 224.0.0.0/4 (Multicast) & 240.0.0.0/4 (Reserved/Broadcast)
            if (b[0] >= 224) return true;

            return false;
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast || ip.IsIPv6Teredo)
            {
                return true;
            }

            var b = ip.GetAddressBytes();
            // fc00::/7 (Unique Local Address)
            if ((b[0] & 0xFE) == 0xFC) return true;
            // fe80::/10 (Link-local)
            if (b[0] == 0xFE && (b[1] & 0xC0) == 0x80) return true;
            // ff00::/8 (Multicast)
            if (b[0] == 0xFF) return true;
            // 2001:db8::/32 (Documentation)
            if (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x0D && b[3] == 0xB8) return true;

            // 6to4 (2002::/16) embeds IPv4 in bytes 2..5
            if (b[0] == 0x20 && b[1] == 0x02)
            {
                var v4 = new IPAddress(new[] { b[2], b[3], b[4], b[5] });
                if (IsBlockedIpAddress(v4)) return true;
            }

            // NAT64 well-known prefix (64:ff9b::/96) embeds IPv4 in bytes 12..15
            if (b[0] == 0x00 && b[1] == 0x64 && b[2] == 0xFF && b[3] == 0x9B &&
                b[4] == 0 && b[5] == 0 && b[6] == 0 && b[7] == 0 &&
                b[8] == 0 && b[9] == 0 && b[10] == 0 && b[11] == 0)
            {
                var v4 = new IPAddress(new[] { b[12], b[13], b[14], b[15] });
                if (IsBlockedIpAddress(v4)) return true;
            }

            return false;
        }

        return true;
    }
}

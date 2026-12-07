using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Fibotrail.Server.OAuth;

/// <summary>A client metadata document that passed every check.</summary>
/// <param name="ClientId">The document's URL, which is the client ID.</param>
/// <param name="Name">The <c>client_name</c>, as the consent screen shows it.</param>
/// <param name="RedirectUris">The exact redirect addresses the client may use.</param>
public sealed record ClientMetadata(string ClientId, string Name, IReadOnlyList<string> RedirectUris);

/// <summary>
/// The pure rules of the OAuth server: PKCE, the client metadata document, addresses, and tokens.
/// No database and no network, so each rule is tested with plain values. See
/// docs/specs/mcp-oauth.md and ADR-027.
/// </summary>
public static class OAuthRules
{
    /// <summary>The one scope. It reads what the MCP tools return, and nothing else.</summary>
    public const string Scope = "mcp:read";

    /// <summary>The largest client metadata document Fibotrail reads.</summary>
    public const int MaxMetadataBytes = 5 * 1024;

    /// <summary>
    /// True for a PKCE code challenge or verifier: 43 to 128 characters of
    /// <c>A–Z a–z 0–9 - . _ ~</c> (RFC 7636).
    /// </summary>
    public static bool IsPkceValue(string? value) =>
        value is { Length: >= 43 and <= 128 } && value.All(IsUnreserved);

    /// <summary>True when <c>BASE64URL(SHA256(verifier))</c> equals the challenge, compared in constant time.</summary>
    public static bool VerifierMatches(string? verifier, string challenge)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        if (!IsPkceValue(verifier)) return false;
        var computed = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier!)));
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(computed), Encoding.ASCII.GetBytes(challenge));
    }

    /// <summary>
    /// Checks a client metadata document's body against its URL. Returns the metadata, or the reason
    /// it was refused, which names the field and never echoes a value from the document.
    /// </summary>
    public static (ClientMetadata? Metadata, string? Problem) ParseClientMetadata(string clientId, string body)
    {
        ArgumentNullException.ThrowIfNull(clientId);
        ArgumentNullException.ThrowIfNull(body);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return (null, "The client's metadata isn't valid JSON.");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return (null, "The client's metadata isn't a JSON object.");

            if (!root.TryGetProperty("client_id", out var id) || id.ValueKind != JsonValueKind.String || !string.Equals(id.GetString(), clientId, StringComparison.Ordinal))
            {
                return (null, "The client's metadata names a different client_id than its address.");
            }

            if (!root.TryGetProperty("client_name", out var name) || name.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(name.GetString()))
            {
                return (null, "The client's metadata has no client_name.");
            }

            if (!root.TryGetProperty("redirect_uris", out var uris) || uris.ValueKind != JsonValueKind.Array || uris.GetArrayLength() == 0
                || uris.EnumerateArray().Any(uri => uri.ValueKind != JsonValueKind.String || string.IsNullOrEmpty(uri.GetString())))
            {
                return (null, "The client's metadata has no list of redirect_uris.");
            }

            if (root.TryGetProperty("token_endpoint_auth_method", out var method)
                && (method.ValueKind != JsonValueKind.String || method.GetString() != "none"))
            {
                return (null, "The client's metadata asks for a client secret, and Fibotrail supports only public clients.");
            }

            return (new ClientMetadata(clientId, name.GetString()!.Trim(), [.. uris.EnumerateArray().Select(uri => uri.GetString()!)]), null);
        }
    }

    /// <summary>
    /// True for an address a client metadata fetch may connect to: a public unicast address. Loopback,
    /// private, link-local, unique-local, carrier-grade NAT, multicast, and unspecified addresses are refused.
    /// </summary>
    public static bool IsPublicAddress(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address)) return false;

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var bytes = address.GetAddressBytes();
            return bytes[0] switch
            {
                0 or 10 or 127 => false,
                100 when bytes[1] >= 64 && bytes[1] <= 127 => false,
                169 when bytes[1] == 254 => false,
                172 when bytes[1] >= 16 && bytes[1] <= 31 => false,
                192 when bytes[1] == 168 => false,
                >= 224 => false,
                _ => true,
            };
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var first = address.GetAddressBytes()[0];
            return !(address.Equals(IPAddress.IPv6None) || address.IsIPv6LinkLocal || address.IsIPv6SiteLocal
                || address.IsIPv6Multicast || (first & 0xFE) == 0xFC);
        }

        return false;
    }

    /// <summary>True for a client ID Fibotrail may fetch: an <c>https</c> URL with a path.</summary>
    public static bool IsClientIdUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.AbsolutePath.Length > 1
        && string.IsNullOrEmpty(uri.Fragment)
        && string.IsNullOrEmpty(uri.UserInfo);

    /// <summary>True when a redirect address goes back to this computer, so the consent screen warns.</summary>
    public static bool IsLoopbackRedirect(string redirectUri) =>
        Uri.TryCreate(redirectUri, UriKind.Absolute, out var uri)
        && (uri.IsLoopback || string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// How long to keep a fetched client document: its <c>max-age</c>, at most 24 hours, and 5
    /// minutes when it gives none.
    /// </summary>
    public static TimeSpan CacheLifetime(TimeSpan? maxAge) =>
        maxAge is not { } age ? TimeSpan.FromMinutes(5)
        : age <= TimeSpan.Zero ? TimeSpan.Zero
        : age > TimeSpan.FromHours(24) ? TimeSpan.FromHours(24)
        : age;

    /// <summary>
    /// True for a place sign-in may return to: the authorize screen on this server, and nothing
    /// else, so sign-in can't be used to send a person to another site.
    /// </summary>
    public static bool IsSignInReturn(string? value) =>
        value is not null
        && value.StartsWith("/oauth/authorize?", StringComparison.Ordinal)
        && !value.Contains('\\', StringComparison.Ordinal)
        && !value.Any(char.IsControl);

    /// <summary>A new code or token: 32 random bytes, base64url.</summary>
    public static string NewSecret() => Base64Url(RandomNumberGenerator.GetBytes(32));

    /// <summary>The SHA-256 of a code or token, as the database keeps it.</summary>
    public static string Hash(string secret)
    {
        ArgumentNullException.ThrowIfNull(secret);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
    }

    /// <summary>A redirect address with the query fields added, keeping any query it already has.</summary>
    public static string WithQuery(string redirectUri, IEnumerable<KeyValuePair<string, string?>> fields)
    {
        ArgumentNullException.ThrowIfNull(redirectUri);
        var builder = new StringBuilder(redirectUri);
        var separator = redirectUri.Contains('?', StringComparison.Ordinal) ? '&' : '?';
        foreach (var (key, value) in fields)
        {
            if (value is null) continue;
            builder.Append(separator).Append(Uri.EscapeDataString(key)).Append('=').Append(Uri.EscapeDataString(value));
            separator = '&';
        }

        return builder.ToString();
    }

    private static bool IsUnreserved(char c) =>
        c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '.' or '_' or '~';

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

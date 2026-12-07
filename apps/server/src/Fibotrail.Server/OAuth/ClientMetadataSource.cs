using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace Fibotrail.Server.OAuth;

/// <summary>The answer to a client lookup: the checked metadata, or why the client can't sign in.</summary>
public sealed record ClientLookup(ClientMetadata? Metadata, string? Problem);

/// <summary>
/// How the client metadata fetch reaches the network. Production uses a handler that refuses private
/// addresses when it connects. Tests put a stand-in in its place.
/// </summary>
public sealed class ClientMetadataTransport(HttpMessageHandler handler)
{
    public HttpMessageHandler Handler { get; } = handler;

    /// <summary>
    /// A handler that follows no redirect, sends no cookie, and checks each address when it connects,
    /// so a host that resolves to a loopback or private address is refused, even after a DNS change.
    /// </summary>
    public static ClientMetadataTransport Guarded() => new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = true,
        ConnectTimeout = ClientMetadataSource.Timeout,
        ConnectCallback = ConnectToPublicAddressAsync,
    });

    /// <summary>Resolves the host and connects only when every address it resolves to is public.</summary>
    internal static async ValueTask<Stream> ConnectToPublicAddressAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken);
        if (addresses.Length == 0 || !addresses.All(OAuthRules.IsPublicAddress))
        {
            throw new HttpRequestException("The client's metadata host resolves to an address that isn't public.");
        }

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}

/// <summary>
/// Fetches and checks a client's metadata document (CIMD), and keeps it for its cache lifetime.
/// Only a client ID on <c>MCP_OAUTH_CLIENTS</c> is fetched. See docs/specs/mcp-oauth.md.
/// </summary>
public sealed partial class ClientMetadataSource : IDisposable
{
    /// <summary>The longest a fetch may take, from connecting to the last byte.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    public const string NotListed =
        "This client isn't on the list of clients allowed to sign in. Add its metadata address to MCP_OAUTH_CLIENTS to allow it.";

    private readonly HttpClient _http;
    private readonly ServerSettings _settings;
    private readonly TimeProvider _time;
    private readonly ILogger<ClientMetadataSource> _logger;
    private readonly ConcurrentDictionary<string, (ClientMetadata Metadata, DateTimeOffset Until)> _cache = new(StringComparer.Ordinal);

    public ClientMetadataSource(ClientMetadataTransport transport, ServerSettings settings, TimeProvider time, ILogger<ClientMetadataSource> logger)
    {
        ArgumentNullException.ThrowIfNull(transport);
        _http = new HttpClient(transport.Handler, disposeHandler: false) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
        _settings = settings;
        _time = time;
        _logger = logger;
    }

    /// <summary>Looks up a client by its ID. Never throws for a client's fault: the answer says what went wrong.</summary>
    public async Task<ClientLookup> GetAsync(string? clientId, CancellationToken cancellationToken)
    {
        if (clientId is null || !_settings.McpOAuthClients.Contains(clientId, StringComparer.Ordinal))
        {
            return new ClientLookup(null, NotListed);
        }

        if (_cache.TryGetValue(clientId, out var cached) && _time.GetUtcNow() < cached.Until)
        {
            return new ClientLookup(cached.Metadata, null);
        }

        var (metadata, problem, maxAge) = await FetchAsync(clientId, cancellationToken);
        if (metadata is null)
        {
            LogFetchFailed(_logger, clientId, problem!);
            return new ClientLookup(null, problem);
        }

        var lifetime = OAuthRules.CacheLifetime(maxAge);
        if (lifetime > TimeSpan.Zero)
        {
            _cache[clientId] = (metadata, _time.GetUtcNow() + lifetime);
        }

        return new ClientLookup(metadata, null);
    }

    private async Task<(ClientMetadata? Metadata, string? Problem, TimeSpan? MaxAge)> FetchAsync(string clientId, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, clientId);
            request.Headers.Accept.ParseAdd("application/json");
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);

            if ((int)response.StatusCode is >= 300 and < 400)
            {
                return (null, "The client's metadata address redirects, and Fibotrail doesn't follow redirects.", null);
            }

            if (response.StatusCode != HttpStatusCode.OK)
            {
                return (null, $"The client's metadata address answered {(int)response.StatusCode}.", null);
            }

            if (response.Content.Headers.ContentLength > OAuthRules.MaxMetadataBytes)
            {
                return (null, "The client's metadata is larger than 5 KB.", null);
            }

            var body = await ReadLimitedAsync(response.Content, timeout.Token);
            if (body is null)
            {
                return (null, "The client's metadata is larger than 5 KB.", null);
            }

            var (metadata, problem) = OAuthRules.ParseClientMetadata(clientId, body);
            return (metadata, problem, response.Headers.CacheControl?.MaxAge);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (null, "The client's metadata took longer than 5 seconds to fetch.", null);
        }
        catch (HttpRequestException)
        {
            return (null, "The client's metadata couldn't be fetched.", null);
        }
    }

    private static async Task<string?> ReadLimitedAsync(HttpContent content, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        var buffer = new byte[OAuthRules.MaxMetadataBytes + 1];
        var total = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer.AsMemory(total), cancellationToken)) > 0)
        {
            total += read;
            if (total > OAuthRules.MaxMetadataBytes) return null;
        }

        return System.Text.Encoding.UTF8.GetString(buffer, 0, total);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "OAuth client {ClientId} can't sign in: {Problem}")]
    private static partial void LogFetchFailed(ILogger logger, string clientId, string problem);

    public void Dispose() => _http.Dispose();
}

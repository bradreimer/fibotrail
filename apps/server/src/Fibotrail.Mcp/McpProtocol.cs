using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Fibotrail.Mcp;

/// <summary>The answer to one HTTP request to <c>/mcp</c>.</summary>
/// <param name="Status">The HTTP status.</param>
/// <param name="Body">The JSON body, or null when there is none (a notification gets 202).</param>
/// <param name="Tool">The tool that was called, for the log.</param>
/// <param name="ToolFailed">True when the tool returned an error.</param>
/// <param name="ArgumentNames">The names of the arguments, set only for a failed call. Never their values.</param>
public sealed record McpReply(int Status, string? Body, string? Tool = null, bool ToolFailed = false, IReadOnlyList<string>? ArgumentNames = null);

/// <summary>
/// The MCP headers of one HTTP request. Revision 2026-07-28 requires them and checks them against
/// the body. Older revisions ignore them.
/// </summary>
/// <param name="ProtocolVersion">The <c>MCP-Protocol-Version</c> header.</param>
/// <param name="Method">The <c>Mcp-Method</c> header.</param>
/// <param name="Name">The <c>Mcp-Name</c> header: the tool name of a <c>tools/call</c>.</param>
public sealed record McpHeaders(string? ProtocolVersion, string? Method, string? Name)
{
    /// <summary>No MCP headers, as an older client sends.</summary>
    public static readonly McpHeaders None = new(null, null, null);
}

/// <summary>
/// The Model Context Protocol, as much of it as a read-only server with tools needs: JSON-RPC 2.0
/// over the streamable HTTP transport, answering each POST with one JSON body. It holds no state
/// and no session. Pure: the caller passes a loader for the data, so it is tested with plain text.
/// See ADR-018 and docs/specs/mcp-server.md#protocol-versions.
/// </summary>
/// <remarks>
/// Two kinds of client. A modern one (2026-07-28) has no handshake: every request names its
/// version in <c>_meta</c> and repeats it in headers. A legacy one (2025-11-25 and older) opens
/// with <c>initialize</c>, and its later requests carry no version in <c>_meta</c>. A request with
/// a version in <c>_meta</c>, or a <c>server/discover</c>, is modern. Everything else is legacy.
/// </remarks>
public static class McpProtocol
{
    /// <summary>The newest revision, and the only modern one.</summary>
    public const string LatestVersion = "2026-07-28";

    /// <summary>The newest revision that opens with <c>initialize</c>.</summary>
    public const string LatestLegacyVersion = "2025-11-25";

    private static readonly string[] ModernVersions = [LatestVersion];

    private static readonly string[] LegacyVersions = [LatestLegacyVersion, "2025-06-18", "2025-03-26", "2024-11-05"];

    private const string VersionKey = "io.modelcontextprotocol/protocolVersion";
    private const string CapabilitiesKey = "io.modelcontextprotocol/clientCapabilities";
    private const string ServerInfoKey = "io.modelcontextprotocol/serverInfo";

    // JSON-RPC error codes from the 2026-07-28 revision.
    private const int HeaderMismatchCode = -32020;
    private const int UnsupportedVersionCode = -32022;

    /// <summary>
    /// How long a client may keep the tool list and the discover result: one hour. The list only
    /// changes with a new release of Fibotrail. Both are the same for every caller, so any cache may
    /// share them.
    /// </summary>
    private const long CacheMilliseconds = 3_600_000;
    private const string CacheScope = "public";

    private const string Instructions =
        "Fibotrail answers questions about the trips in a photo library: trips, countries, and collection places such as Disney parks. " +
        "Results hold counts, dates, and country, continent, collection, and park names only. They never hold photos, coordinates, or trip names. " +
        "Start with list_collections or list_countries to see what exists, then ask for the one you need.";

    private static readonly JsonSerializerOptions ResultOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>The JSON text of a tool result, as the model reads it.</summary>
    public static string Serialize(object result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return JsonSerializer.Serialize(result, result.GetType(), ResultOptions);
    }

    /// <summary>Answers one request body with no MCP headers, as from a legacy client.</summary>
    /// <param name="loadData">Builds the data a tool reads. It runs only for a tool call.</param>
    public static Task<McpReply> HandleAsync(string body, string serverVersion, Func<CancellationToken, Task<McpData>> loadData, CancellationToken cancellationToken) =>
        HandleAsync(body, McpHeaders.None, serverVersion, loadData, cancellationToken);

    /// <summary>Answers one request body and its MCP headers.</summary>
    /// <param name="loadData">Builds the data a tool reads. It runs only for a tool call.</param>
    public static async Task<McpReply> HandleAsync(string body, McpHeaders headers, string serverVersion, Func<CancellationToken, Task<McpData>> loadData, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(loadData);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return Error(400, null, -32700, "The request isn't valid JSON.");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Error(400, null, -32600, "Send one JSON-RPC request at a time. Batches aren't supported.");
            }

            var hasId = root.TryGetProperty("id", out var id) && id.ValueKind is JsonValueKind.String or JsonValueKind.Number;
            var method = root.TryGetProperty("method", out var methodElement) && methodElement.ValueKind == JsonValueKind.String ? methodElement.GetString() : null;

            // A response from the client, or a notification, gets no answer body.
            if (method is null)
            {
                return root.TryGetProperty("result", out _) || root.TryGetProperty("error", out _)
                    ? new McpReply(202, null)
                    : Error(400, hasId ? id : null, -32600, "The request has no method.");
            }

            if (!hasId) return new McpReply(202, null);

            root.TryGetProperty("params", out var parameters);
            var meta = parameters.ValueKind == JsonValueKind.Object && parameters.TryGetProperty("_meta", out var metaElement) && metaElement.ValueKind == JsonValueKind.Object
                ? metaElement
                : default;
            var hasVersion = meta.ValueKind == JsonValueKind.Object && meta.TryGetProperty(VersionKey, out _);
            var modern = method != "initialize" && (hasVersion || method == "server/discover");

            return modern
                ? await HandleModernAsync(id, method, parameters, meta, headers, serverVersion, loadData, cancellationToken)
                : await HandleLegacyAsync(id, method, parameters, serverVersion, loadData, cancellationToken);
        }
    }

    private static async Task<McpReply> HandleLegacyAsync(JsonElement id, string method, JsonElement parameters, string serverVersion, Func<CancellationToken, Task<McpData>> loadData, CancellationToken cancellationToken)
    {
        switch (method)
        {
            case "initialize":
                return Result(id, Initialize(parameters, serverVersion));
            case "ping":
                return Result(id, new JsonObject());
            case "tools/list":
                return Result(id, ToolList());
            case "tools/call":
                return await CallAsync(id, parameters, loadData, cancellationToken);
            default:
                return Error(200, id, -32601, $"The method '{method}' isn't supported. This server offers tools only.");
        }
    }

    /// <summary>
    /// A 2026-07-28 request. The version and capabilities in <c>_meta</c> are required, and the
    /// headers must repeat the version, the method, and a tool call's name. Every result says
    /// <c>resultType</c> and names the server.
    /// </summary>
    private static async Task<McpReply> HandleModernAsync(JsonElement id, string method, JsonElement parameters, JsonElement meta, McpHeaders headers, string serverVersion, Func<CancellationToken, Task<McpData>> loadData, CancellationToken cancellationToken)
    {
        var version = meta.ValueKind == JsonValueKind.Object && meta.TryGetProperty(VersionKey, out var versionElement) && versionElement.ValueKind == JsonValueKind.String
            ? versionElement.GetString()
            : null;
        if (version is null)
        {
            return Error(400, id, -32602, $"The request needs '{VersionKey}' in params._meta.");
        }

        if (!meta.TryGetProperty(CapabilitiesKey, out var capabilities) || capabilities.ValueKind != JsonValueKind.Object)
        {
            return Error(400, id, -32602, $"The request needs '{CapabilitiesKey}' in params._meta.");
        }

        if (HeaderMismatch(method, parameters, version, headers) is { } header)
        {
            return Error(400, id, HeaderMismatchCode, $"Header mismatch: {header} is missing or doesn't match the body.");
        }

        if (!ModernVersions.Contains(version, StringComparer.Ordinal))
        {
            var data = new JsonObject
            {
                ["supported"] = new JsonArray([.. ModernVersions.Concat(LegacyVersions).Select(supported => (JsonNode)supported)]),
                ["requested"] = version,
            };
            return Error(400, id, UnsupportedVersionCode, "Unsupported protocol version", data);
        }

        McpReply reply;
        switch (method)
        {
            case "server/discover":
                reply = Result(id, Discover());
                break;
            case "tools/list":
                var list = ToolList();
                list["ttlMs"] = CacheMilliseconds;
                list["cacheScope"] = CacheScope;
                reply = Result(id, list);
                break;
            case "tools/call":
                reply = await CallAsync(id, parameters, loadData, cancellationToken);
                break;
            default:
                return Error(404, id, -32601, $"The method '{method}' isn't supported. This server offers tools only.");
        }

        return Modernize(reply, serverVersion);
    }

    /// <summary>
    /// The name of the first MCP header that is missing or disagrees with the body, or null when all
    /// agree. <c>Mcp-Name</c> is checked only for a tool call, the one method here that has a name.
    /// </summary>
    private static string? HeaderMismatch(string method, JsonElement parameters, string version, McpHeaders headers)
    {
        if (!string.Equals(DecodeHeader(headers.ProtocolVersion), version, StringComparison.Ordinal)) return "MCP-Protocol-Version";
        if (!string.Equals(DecodeHeader(headers.Method), method, StringComparison.Ordinal)) return "Mcp-Method";
        if (method == "tools/call")
        {
            var name = parameters.ValueKind == JsonValueKind.Object && parameters.TryGetProperty("name", out var nameElement) && nameElement.ValueKind == JsonValueKind.String
                ? nameElement.GetString()
                : null;
            if (!string.Equals(DecodeHeader(headers.Name), name, StringComparison.Ordinal)) return "Mcp-Name";
        }

        return null;
    }

    /// <summary>
    /// A header value. A value that isn't plain ASCII arrives as <c>=?base64?…?=</c>, and is
    /// decoded before it's compared. A sentinel that isn't valid Base64 is returned as it came,
    /// so it never matches.
    /// </summary>
    public static string? DecodeHeader(string? value)
    {
        const string Start = "=?base64?";
        const string End = "?=";
        if (value is null || !value.StartsWith(Start, StringComparison.Ordinal) || !value.EndsWith(End, StringComparison.Ordinal) || value.Length < Start.Length + End.Length)
        {
            return value;
        }

        try
        {
            return System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(value[Start.Length..^End.Length]));
        }
        catch (FormatException)
        {
            return value;
        }
    }

    private static JsonObject Discover() => new()
    {
        ["supportedVersions"] = new JsonArray([.. ModernVersions.Concat(LegacyVersions).Select(version => (JsonNode)version)]),
        ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
        ["instructions"] = Instructions,
        ["ttlMs"] = CacheMilliseconds,
        ["cacheScope"] = CacheScope,
    };

    /// <summary>
    /// Adds <c>resultType</c> and the server's name and version to a 2026-07-28 result. An error,
    /// such as an unknown tool, has no result and is left as it is.
    /// </summary>
    private static McpReply Modernize(McpReply reply, string serverVersion)
    {
        if (reply.Body is null || JsonNode.Parse(reply.Body) is not JsonObject message || message["result"] is not JsonObject result)
        {
            return reply;
        }

        result["resultType"] = "complete";
        result["_meta"] = new JsonObject { [ServerInfoKey] = new JsonObject { ["name"] = "fibotrail", ["version"] = serverVersion } };
        return reply with { Body = message.ToJsonString() };
    }

    private static JsonObject Initialize(JsonElement parameters, string serverVersion)
    {
        var requested = parameters.ValueKind == JsonValueKind.Object && parameters.TryGetProperty("protocolVersion", out var version) && version.ValueKind == JsonValueKind.String
            ? version.GetString()
            : null;
        return new JsonObject
        {
            ["protocolVersion"] = requested is not null && LegacyVersions.Contains(requested, StringComparer.Ordinal) ? requested : LatestLegacyVersion,
            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject { ["listChanged"] = false } },
            ["serverInfo"] = new JsonObject { ["name"] = "fibotrail", ["version"] = serverVersion },
            ["instructions"] = Instructions,
        };
    }

    private static JsonObject ToolList() => new()
    {
        ["tools"] = new JsonArray([.. McpTools.All.Select(tool => (JsonNode)new JsonObject
        {
            ["name"] = tool.Name,
            ["description"] = tool.Description,
            ["inputSchema"] = JsonNode.Parse(tool.InputSchema),
        })]),
    };

    private static async Task<McpReply> CallAsync(JsonElement id, JsonElement parameters, Func<CancellationToken, Task<McpData>> loadData, CancellationToken cancellationToken)
    {
        var name = parameters.ValueKind == JsonValueKind.Object && parameters.TryGetProperty("name", out var nameElement) && nameElement.ValueKind == JsonValueKind.String
            ? nameElement.GetString()
            : null;
        if (name is null) return Error(200, id, -32602, "A tool call needs a tool name.");
        if (McpTools.Find(name) is not { } tool) return Error(200, id, -32602, $"There is no tool '{name}'.");

        var arguments = parameters.TryGetProperty("arguments", out var argumentsElement) ? argumentsElement : default;
        var args = new ToolArgs(arguments);
        var data = await loadData(cancellationToken);

        object? result = null;
        string? failure = null;
        try
        {
            result = tool.Run(data, args);
        }
        catch (ToolInputException exception)
        {
            failure = exception.Message;
        }

        var content = new JsonObject();
        if (failure is null)
        {
            content["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = Serialize(result!) });
            content["structuredContent"] = JsonNode.Parse(Serialize(result!));
            content["isError"] = false;
        }
        else
        {
            content["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = failure });
            content["isError"] = true;
        }

        var reply = Result(id, content);
        return reply with { Tool = tool.Name, ToolFailed = failure is not null, ArgumentNames = failure is null ? null : args.Names };
    }

    private static McpReply Result(JsonElement id, JsonNode result) =>
        new(200, new JsonObject { ["jsonrpc"] = "2.0", ["id"] = JsonNode.Parse(id.GetRawText()), ["result"] = result }.ToJsonString());

    private static McpReply Error(int status, JsonElement? id, int code, string message, JsonObject? data = null)
    {
        var error = new JsonObject { ["code"] = code, ["message"] = message };
        if (data is not null) error["data"] = data;
        return new(status, new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id is { } element ? JsonNode.Parse(element.GetRawText()) : null,
            ["error"] = error,
        }.ToJsonString());
    }

    private static McpReply Error(int status, JsonElement id, int code, string message, JsonObject? data = null) => Error(status, (JsonElement?)id, code, message, data);
}

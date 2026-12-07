using System.Text;
using System.Text.Json.Nodes;

namespace Fibotrail.Mcp.Tests;

/// <summary>Revision 2026-07-28: no handshake, a version in every request, and checked headers.</summary>
public class ModernProtocolTests
{
    private const string Version = "2026-07-28";

    private static readonly McpData Data = Fixture.Data();

    private static string Meta(string version = Version) =>
        $$$"""{"io.modelcontextprotocol/protocolVersion":"{{{version}}}","io.modelcontextprotocol/clientCapabilities":{}}""";

    private static string Request(string method, string? tool = null, string arguments = "{}", string? meta = null)
    {
        var call = tool is null ? string.Empty : $$$"""
            "name":"{{{tool}}}","arguments":{{{arguments}}},
            """;
        return $$$"""{"jsonrpc":"2.0","id":1,"method":"{{{method}}}","params":{{{{call}}}"_meta":{{{meta ?? Meta()}}}}}""";
    }

    private static McpHeaders Headers(string method, string? name = null, string version = Version) => new(version, method, name);

    private static Task<McpReply> SendAsync(string body, McpHeaders headers) =>
        McpProtocol.HandleAsync(body, headers, "1.2.3", _ => Task.FromResult(Data), CancellationToken.None);

    private static JsonNode Json(McpReply reply) => JsonNode.Parse(reply.Body!)!;

    [Fact]
    public async Task Discover_lists_the_versions_the_tools_capability_and_the_server()
    {
        var reply = await SendAsync(Request("server/discover"), Headers("server/discover"));

        Assert.Equal(200, reply.Status);
        var result = Json(reply)["result"]!;
        Assert.Equal("complete", (string?)result["resultType"]);
        Assert.Equal(
            ["2026-07-28", "2025-11-25", "2025-06-18", "2025-03-26", "2024-11-05"],
            result["supportedVersions"]!.AsArray().Select(version => (string?)version));
        Assert.NotNull(result["capabilities"]!["tools"]);
        Assert.Equal("fibotrail", (string?)result["_meta"]!["io.modelcontextprotocol/serverInfo"]!["name"]);
        Assert.Equal("1.2.3", (string?)result["_meta"]!["io.modelcontextprotocol/serverInfo"]!["version"]);
        Assert.Equal(3_600_000, (long?)result["ttlMs"]);
        Assert.Equal("public", (string?)result["cacheScope"]);
        Assert.False(string.IsNullOrWhiteSpace((string?)result["instructions"]));
    }

    [Fact]
    public async Task The_first_request_can_list_the_tools_with_no_handshake()
    {
        var reply = await SendAsync(Request("tools/list"), Headers("tools/list"));

        Assert.Equal(200, reply.Status);
        var result = Json(reply)["result"]!;
        Assert.Equal(7, result["tools"]!.AsArray().Count);
        Assert.Equal("complete", (string?)result["resultType"]);
        Assert.Equal(3_600_000, (long?)result["ttlMs"]);
        Assert.Equal("public", (string?)result["cacheScope"]);
    }

    [Fact]
    public async Task A_tool_call_returns_the_same_content_as_a_legacy_call_plus_the_result_type()
    {
        var modern = await SendAsync(
            Request("tools/call", "collection_visits", """{"collection":"disney-parks"}"""),
            Headers("tools/call", "collection_visits"));
        var legacy = await McpProtocol.HandleAsync(
            """{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"collection_visits","arguments":{"collection":"disney-parks"}}}""",
            "1.2.3", _ => Task.FromResult(Data), CancellationToken.None);

        var result = Json(modern)["result"]!.AsObject();
        Assert.Equal("complete", (string?)result["resultType"]);
        Assert.Equal("collection_visits", modern.Tool);
        Assert.False((bool)result["isError"]!);

        var legacyResult = Json(legacy)["result"]!.AsObject();
        Assert.Null(legacyResult["resultType"]);
        Assert.True(JsonNode.DeepEquals(legacyResult["structuredContent"], result["structuredContent"]));
        Assert.True(JsonNode.DeepEquals(legacyResult["content"], result["content"]));
    }

    [Fact]
    public async Task A_missing_version_in_meta_on_discover_is_a_400_invalid_params()
    {
        var reply = await SendAsync("""{"jsonrpc":"2.0","id":1,"method":"server/discover","params":{}}""", Headers("server/discover"));

        Assert.Equal(400, reply.Status);
        Assert.Equal(-32602, (int?)Json(reply)["error"]!["code"]);
    }

    [Fact]
    public async Task Missing_client_capabilities_is_a_400_invalid_params()
    {
        var reply = await SendAsync(
            Request("tools/list", meta: """{"io.modelcontextprotocol/protocolVersion":"2026-07-28"}"""),
            Headers("tools/list"));

        Assert.Equal(400, reply.Status);
        Assert.Equal(-32602, (int?)Json(reply)["error"]!["code"]);
    }

    [Fact]
    public async Task An_unsupported_version_is_a_400_that_lists_the_supported_ones()
    {
        var reply = await SendAsync(Request("tools/list", meta: Meta("1900-01-01")), Headers("tools/list", version: "1900-01-01"));

        Assert.Equal(400, reply.Status);
        var error = Json(reply)["error"]!;
        Assert.Equal(-32022, (int?)error["code"]);
        Assert.Equal("1900-01-01", (string?)error["data"]!["requested"]);
        Assert.Contains("2026-07-28", error["data"]!["supported"]!.AsArray().Select(version => (string?)version));
    }

    [Fact]
    public async Task A_legacy_version_in_meta_is_unsupported_because_it_needs_a_handshake()
    {
        var reply = await SendAsync(Request("tools/list", meta: Meta("2025-06-18")), Headers("tools/list", version: "2025-06-18"));

        Assert.Equal(400, reply.Status);
        Assert.Equal(-32022, (int?)Json(reply)["error"]!["code"]);
    }

    public static TheoryData<string, McpHeaders> BadHeaders() => new()
    {
        { "no headers", McpHeaders.None },
        { "no version", new McpHeaders(null, "tools/call", "list_collections") },
        { "another version", new McpHeaders("2025-11-25", "tools/call", "list_collections") },
        { "no method", new McpHeaders(Version, null, "list_collections") },
        { "another method", new McpHeaders(Version, "tools/list", "list_collections") },
        { "no name", new McpHeaders(Version, "tools/call", null) },
        { "another name", new McpHeaders(Version, "tools/call", "get_trip") },
        { "a name in another case", new McpHeaders(Version, "tools/call", "LIST_COLLECTIONS") },
    };

    [Theory]
    [MemberData(nameof(BadHeaders))]
    public async Task A_missing_or_mismatched_header_is_a_400_header_mismatch(string why, McpHeaders headers)
    {
        var loads = 0;
        var reply = await McpProtocol.HandleAsync(
            Request("tools/call", "list_collections"),
            headers,
            "1.2.3",
            _ =>
            {
                loads++;
                return Task.FromResult(Data);
            },
            CancellationToken.None);

        Assert.True(reply.Status == 400, why);
        Assert.Equal(-32020, (int?)Json(reply)["error"]!["code"]);
        Assert.Equal(0, loads);
    }

    [Fact]
    public async Task A_name_header_in_base64_is_decoded_before_it_is_compared()
    {
        var encoded = $"=?base64?{Convert.ToBase64String(Encoding.UTF8.GetBytes("list_collections"))}?=";

        var reply = await SendAsync(
            Request("tools/call", "list_collections"),
            Headers("tools/call", encoded));

        Assert.Equal(200, reply.Status);
        Assert.Equal("complete", (string?)Json(reply)["result"]!["resultType"]);
    }

    [Theory]
    [InlineData("=?base64?not base64!?=")]
    [InlineData("=?base64?abc?=")]
    public void A_bad_base64_header_is_kept_as_it_came_so_it_never_matches(string value)
    {
        Assert.Equal(value, McpProtocol.DecodeHeader(value));
    }

    [Theory]
    [InlineData("ping")]
    [InlineData("resources/list")]
    [InlineData("subscriptions/listen")]
    public async Task A_method_this_server_doesnt_offer_is_a_404_method_not_found(string method)
    {
        var reply = await SendAsync(Request(method), Headers(method));

        Assert.Equal(404, reply.Status);
        Assert.Equal(-32601, (int?)Json(reply)["error"]!["code"]);
    }

    [Fact]
    public async Task An_unknown_tool_is_an_invalid_params_error_with_no_result_type()
    {
        var reply = await SendAsync(
            Request("tools/call", "run_sql"),
            Headers("tools/call", "run_sql"));

        Assert.Equal(-32602, (int?)Json(reply)["error"]!["code"]);
        Assert.Null(Json(reply)["result"]);
    }

    [Fact]
    public async Task A_legacy_request_with_no_meta_ignores_the_headers()
    {
        var reply = await SendAsync("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}""", new McpHeaders("garbage", "nonsense", null));

        Assert.Equal(200, reply.Status);
        Assert.Null(Json(reply)["result"]!["resultType"]);
    }
}

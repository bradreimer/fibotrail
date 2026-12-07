using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Fibotrail.Server.Auth;
using Fibotrail.Server.OAuth;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Fibotrail.Server.Tests;

/// <summary>Stands in for the web when Fibotrail fetches a client's metadata document.</summary>
public sealed class FakeMetadataHandler : HttpMessageHandler
{
    public const string ClientId = "https://vscode.dev/oauth/client-metadata.json";

    public string Body { get; set; } = """
        {
          "client_id": "https://vscode.dev/oauth/client-metadata.json",
          "client_name": "Visual Studio Code",
          "redirect_uris": ["http://127.0.0.1:33418/", "https://vscode.dev/redirect"],
          "grant_types": ["authorization_code", "refresh_token"],
          "token_endpoint_auth_method": "none",
          "application_type": "native"
        }
        """;

    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

    public string? Location { get; set; }

    public int Fetches { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Fetches++;
        var response = new HttpResponseMessage(Status) { Content = new StringContent(Body, Encoding.UTF8, "application/json") };
        if (Location is not null) response.Headers.Location = new Uri(Location);
        return Task.FromResult(response);
    }
}

/// <summary>OAuth sign-in for the MCP route, end to end. See docs/specs/mcp-oauth.md.</summary>
public class OAuthTests
{
    private const string Token = "a-test-token-that-is-at-least-32-chars-long";
    // The test browser sends HTTPS, as a reverse proxy does in production. The raw client below does too.
    private const string Origin = "https://localhost";
    private const string Resource = "https://localhost/mcp";
    private const string Redirect = "http://127.0.0.1:33418/";

    // The example in RFC 7636, appendix B.
    private const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    private const string Challenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";

    private static async Task<(TestApp App, FakeMetadataHandler Web)> StartAsync(IReadOnlyList<string>? clients = null, Microsoft.Extensions.Logging.ILoggerProvider? logging = null)
    {
        var web = new FakeMetadataHandler();
        var app = await TestApp.StartAsync(mcpToken: Token, mcpOAuthClients: clients, oauthTransport: new ClientMetadataTransport(web), logging: logging);
        return (app, web);
    }

    private static Dictionary<string, string> AuthorizeFields(string? state = "xyz") => new()
    {
        ["response_type"] = "code",
        ["client_id"] = FakeMetadataHandler.ClientId,
        ["redirect_uri"] = Redirect,
        ["code_challenge"] = Challenge,
        ["code_challenge_method"] = "S256",
        ["resource"] = Resource,
        ["scope"] = "mcp:read",
        ["state"] = state ?? string.Empty,
    };

    private static string AuthorizePath(Dictionary<string, string> fields) =>
        "/oauth/authorize?" + string.Join('&', fields.Where(field => field.Value.Length > 0).Select(field => $"{Uri.EscapeDataString(field.Key)}={Uri.EscapeDataString(field.Value)}"));

    private static Dictionary<string, string> QueryOf(Uri location) =>
        location.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => pair.Split('=', 2))
            .ToDictionary(pair => Uri.UnescapeDataString(pair[0]), pair => Uri.UnescapeDataString(pair.ElementAtOrDefault(1) ?? string.Empty));

    /// <summary>Signs in, opens the consent screen, and presses Allow. Returns the code.</summary>
    private static async Task<string> ApproveAsync(TestApp app, Browser browser, Dictionary<string, string>? fields = null)
    {
        fields ??= AuthorizeFields();
        var page = await browser.GetAsync(AuthorizePath(fields));
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);

        var answer = await browser.PostAsync("/oauth/authorize", new Dictionary<string, string>(fields) { ["decision"] = "allow" });
        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
        var query = QueryOf(answer.Headers.Location!);
        return query["code"];
    }

    private static HttpClient Client(TestApp app)
    {
        var client = app.App.GetTestClient();
        client.BaseAddress = new Uri(Origin);
        return client;
    }

    private static Task<HttpResponseMessage> TokenAsync(TestApp app, Dictionary<string, string> fields) =>
        Client(app).PostAsync("/oauth/token", new FormUrlEncodedContent(fields));

    private static Dictionary<string, string> CodeGrant(string code, string verifier = Verifier, string redirect = Redirect, string resource = Resource) => new()
    {
        ["grant_type"] = "authorization_code",
        ["code"] = code,
        ["redirect_uri"] = redirect,
        ["client_id"] = FakeMetadataHandler.ClientId,
        ["code_verifier"] = verifier,
        ["resource"] = resource,
    };

    private static async Task<(string Access, string Refresh)> PairOf(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;
        Assert.Equal("Bearer", root.GetProperty("token_type").GetString());
        Assert.Equal(3600, root.GetProperty("expires_in").GetInt32());
        Assert.Equal("mcp:read", root.GetProperty("scope").GetString());
        return (root.GetProperty("access_token").GetString()!, root.GetProperty("refresh_token").GetString()!);
    }

    private static async Task<string?> ErrorOf(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("error").GetString();
    }

    private static Task<HttpResponseMessage> CallMcpAsync(TestApp app, string bearer, string path = "/mcp")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new StringContent("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}""", Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        return Client(app).SendAsync(request);
    }

    [Fact]
    public async Task A_401_from_mcp_names_the_protected_resource_metadata()
    {
        var (app, _) = await StartAsync();
        await using var running = app;

        var response = await CallMcpAsync(app, "wrong");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(
            $"Bearer resource_metadata=\"{Origin}/.well-known/oauth-protected-resource/mcp\", scope=\"mcp:read\"",
            response.Headers.WwwAuthenticate.ToString());
    }

    [Fact]
    public async Task With_oauth_off_the_401_says_only_bearer_and_every_oauth_route_is_404()
    {
        var (app, _) = await StartAsync(clients: []);
        await using var running = app;
        var client = Client(app);

        Assert.Equal("Bearer", (await CallMcpAsync(app, "wrong")).Headers.WwwAuthenticate.ToString());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/.well-known/oauth-protected-resource/mcp")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/.well-known/oauth-authorization-server")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await TokenAsync(app, CodeGrant("x"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(AuthorizePath(AuthorizeFields()))).StatusCode);
    }

    [Fact]
    public async Task With_mcp_off_oauth_is_off_too()
    {
        await using var app = await TestApp.StartAsync(mcpToken: null);

        Assert.Equal(HttpStatusCode.NotFound, (await Client(app).GetAsync("/.well-known/oauth-authorization-server")).StatusCode);
    }

    [Theory]
    [InlineData("/.well-known/oauth-protected-resource")]
    [InlineData("/.well-known/oauth-protected-resource/mcp")]
    public async Task The_protected_resource_metadata_names_fibotrail_as_its_authorization_server(string path)
    {
        var (app, _) = await StartAsync();
        await using var running = app;

        var response = await Client(app).GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;
        Assert.Equal(Resource, root.GetProperty("resource").GetString());
        Assert.Equal([Origin], root.GetProperty("authorization_servers").EnumerateArray().Select(value => value.GetString()));
        Assert.Equal(["mcp:read"], root.GetProperty("scopes_supported").EnumerateArray().Select(value => value.GetString()));
    }

    [Fact]
    public async Task The_authorization_server_metadata_supports_cimd_and_pkce_and_has_no_registration()
    {
        var (app, _) = await StartAsync();
        await using var running = app;

        var response = await Client(app).GetAsync("/.well-known/oauth-authorization-server");

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;
        Assert.Equal(Origin, root.GetProperty("issuer").GetString());
        Assert.Equal($"{Origin}/oauth/authorize", root.GetProperty("authorization_endpoint").GetString());
        Assert.Equal($"{Origin}/oauth/token", root.GetProperty("token_endpoint").GetString());
        Assert.True(root.GetProperty("client_id_metadata_document_supported").GetBoolean());
        Assert.True(root.GetProperty("authorization_response_iss_parameter_supported").GetBoolean());
        Assert.Equal(["S256"], root.GetProperty("code_challenge_methods_supported").EnumerateArray().Select(value => value.GetString()));
        Assert.Equal(["none"], root.GetProperty("token_endpoint_auth_methods_supported").EnumerateArray().Select(value => value.GetString()));
        Assert.False(root.TryGetProperty("registration_endpoint", out _));
    }

    [Fact]
    public async Task Other_well_known_paths_still_answer_404()
    {
        var (app, _) = await StartAsync();
        await using var running = app;
        var client = Client(app);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/.well-known/openid-configuration")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/.well-known/oauth-protected-resource/other")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/.well-known/oauth-authorization-server/mcp")).StatusCode);
    }

    [Fact]
    public async Task The_whole_flow_from_sign_in_to_a_tool_list_works_and_no_secret_reaches_a_log()
    {
        var logs = new CollectingLoggerProvider();
        var (app, _) = await StartAsync(logging: logs);
        await using var running = app;
        // Sets the password. The browser below is a new one, with no session.
        await app.SignedInBrowserAsync();

        // Signed out: the authorize screen sends you to sign in, and sign-in comes back.
        var browser = app.NewBrowser();
        var path = AuthorizePath(AuthorizeFields());
        var first = await browser.GetAsync(path);
        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);
        Assert.Equal("/sign-in?return=" + Uri.EscapeDataString(path), first.Headers.Location!.OriginalString);

        var signInPage = await browser.GetAsync(first.Headers.Location.OriginalString);
        Assert.Contains("name=\"return\"", await signInPage.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        var signedIn = await browser.PostAsync("/sign-in", new() { ["password"] = TestApp.Password, ["return"] = path });
        Assert.Equal(path, signedIn.Headers.Location!.OriginalString);

        // The consent screen.
        var consent = await browser.GetAsync(path);
        var html = await consent.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, consent.StatusCode);
        Assert.Contains("Allow Visual Studio Code to read your trips?", html, StringComparison.Ordinal);
        Assert.Contains("127.0.0.1:33418", html, StringComparison.Ordinal);
        Assert.Contains("Another app on the computer could claim to be it.", html, StringComparison.Ordinal);
        Assert.Contains("form-action 'self' http://127.0.0.1:33418;", consent.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);

        // Allow: a code, the state, and the issuer go back to the client.
        var allowed = await browser.PostAsync("/oauth/authorize", new Dictionary<string, string>(AuthorizeFields()) { ["decision"] = "allow" });
        Assert.Equal(HttpStatusCode.Redirect, allowed.StatusCode);
        var location = allowed.Headers.Location!;
        Assert.StartsWith(Redirect + "?", location.OriginalString, StringComparison.Ordinal);
        var query = QueryOf(location);
        Assert.Equal("xyz", query["state"]);
        Assert.Equal(Origin, query["iss"]);

        // The token endpoint, then the tools.
        var tokenResponse = await TokenAsync(app, CodeGrant(query["code"]));
        Assert.Equal("no-store", tokenResponse.Headers.CacheControl?.ToString());
        var tokenBody = await tokenResponse.Content.ReadAsStringAsync();
        var (access, refresh) = await PairOf(tokenResponse);
        var tools = await CallMcpAsync(app, access);
        Assert.Equal(HttpStatusCode.OK, tools.StatusCode);
        Assert.Contains("collection_visits", await tools.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var logged = string.Join('\n', logs.Lines);
        foreach (var secret in new[] { query["code"], access, refresh, Verifier, Token })
        {
            Assert.DoesNotContain(secret, logged, StringComparison.Ordinal);
        }

        Assert.DoesNotContain(query["code"], tokenBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Dont_allow_sends_access_denied_and_issues_nothing()
    {
        var (app, _) = await StartAsync();
        await using var running = app;
        var browser = await app.SignedInBrowserAsync();
        await browser.GetAsync(AuthorizePath(AuthorizeFields()));

        var denied = await browser.PostAsync("/oauth/authorize", new Dictionary<string, string>(AuthorizeFields()) { ["decision"] = "deny" });

        var query = QueryOf(denied.Headers.Location!);
        Assert.Equal("access_denied", query["error"]);
        Assert.Equal("xyz", query["state"]);
        Assert.False(query.ContainsKey("code"));
        Assert.Equal(0, await app.WithDbAsync(db => Task.FromResult(db.OAuthCodes.Count())));
    }

    public static TheoryData<string, string> BadClients() => new()
    {
        { "different id", """{"client_id":"https://other.example/doc.json","client_name":"X","redirect_uris":["http://127.0.0.1:33418/"]}""" },
        { "no name", """{"client_id":"https://vscode.dev/oauth/client-metadata.json","redirect_uris":["http://127.0.0.1:33418/"]}""" },
        { "no redirects", """{"client_id":"https://vscode.dev/oauth/client-metadata.json","client_name":"X"}""" },
        { "another redirect", """{"client_id":"https://vscode.dev/oauth/client-metadata.json","client_name":"X","redirect_uris":["https://elsewhere.example/cb"]}""" },
        { "too large", "{\"client_id\":\"https://vscode.dev/oauth/client-metadata.json\",\"client_name\":\"" + new string('x', 6000) + "\",\"redirect_uris\":[\"http://127.0.0.1:33418/\"]}" },
    };

    [Theory]
    [MemberData(nameof(BadClients))]
    public async Task A_bad_client_document_shows_the_error_screen_and_never_redirects(string why, string body)
    {
        var (app, web) = await StartAsync();
        await using var running = app;
        web.Body = body;
        var browser = await app.SignedInBrowserAsync();

        var response = await browser.GetAsync(AuthorizePath(AuthorizeFields()));

        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, why);
        Assert.Null(response.Headers.Location);
        Assert.Contains("This app can't sign in", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_client_that_isnt_listed_is_never_fetched()
    {
        var (app, web) = await StartAsync();
        await using var running = app;
        var browser = await app.SignedInBrowserAsync();
        var fields = AuthorizeFields();
        fields["client_id"] = "https://evil.example/oauth/client.json";

        var response = await browser.GetAsync(AuthorizePath(fields));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("MCP_OAUTH_CLIENTS", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(0, web.Fetches);
    }

    [Fact]
    public async Task A_metadata_address_that_redirects_is_refused()
    {
        var (app, web) = await StartAsync();
        await using var running = app;
        web.Status = HttpStatusCode.Found;
        web.Location = "https://elsewhere.example/doc.json";
        var browser = await app.SignedInBrowserAsync();

        var response = await browser.GetAsync(AuthorizePath(AuthorizeFields()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("redirects", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_redirect_uri_the_client_doesnt_list_shows_the_error_screen()
    {
        var (app, _) = await StartAsync();
        await using var running = app;
        var browser = await app.SignedInBrowserAsync();
        var fields = AuthorizeFields();
        fields["redirect_uri"] = "http://127.0.0.1:9999/";

        var response = await browser.GetAsync(AuthorizePath(fields));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(response.Headers.Location);
    }

    [Theory]
    [InlineData("code_challenge", "", "invalid_request")]
    [InlineData("code_challenge_method", "plain", "invalid_request")]
    [InlineData("resource", "https://elsewhere.example/mcp", "invalid_request")]
    [InlineData("response_type", "token", "unsupported_response_type")]
    [InlineData("scope", "mcp:write", "invalid_scope")]
    public async Task A_bad_request_from_a_trusted_client_goes_back_to_it_as_an_error(string field, string value, string error)
    {
        var (app, _) = await StartAsync();
        await using var running = app;
        var browser = await app.SignedInBrowserAsync();
        var fields = AuthorizeFields();
        fields[field] = value;

        var response = await browser.GetAsync(AuthorizePath(fields));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var query = QueryOf(response.Headers.Location!);
        Assert.Equal(error, query["error"]);
        Assert.Equal("xyz", query["state"]);
        Assert.Equal(Origin, query["iss"]);
    }

    [Fact]
    public async Task A_https_redirect_needs_no_loopback_warning()
    {
        var (app, _) = await StartAsync();
        await using var running = app;
        var browser = await app.SignedInBrowserAsync();
        var fields = AuthorizeFields();
        fields["redirect_uri"] = "https://vscode.dev/redirect";

        var consent = await browser.GetAsync(AuthorizePath(fields));
        var html = await consent.Content.ReadAsStringAsync();

        Assert.Contains("vscode.dev", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Another app on the computer", html, StringComparison.Ordinal);
        Assert.Contains("form-action 'self' https://vscode.dev;", consent.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_metadata_document_is_fetched_once_and_kept()
    {
        var (app, web) = await StartAsync();
        await using var running = app;
        var browser = await app.SignedInBrowserAsync();

        await browser.GetAsync(AuthorizePath(AuthorizeFields()));
        await browser.GetAsync(AuthorizePath(AuthorizeFields()));

        Assert.Equal(1, web.Fetches);
    }

    [Fact]
    public async Task A_code_works_once()
    {
        var (app, _) = await StartAsync();
        await using var running = app;
        var code = await ApproveAsync(app, await app.SignedInBrowserAsync());

        await PairOf(await TokenAsync(app, CodeGrant(code)));
        Assert.Equal("invalid_grant", await ErrorOf(await TokenAsync(app, CodeGrant(code))));
    }

    [Fact]
    public async Task A_wrong_verifier_spends_the_code()
    {
        var (app, _) = await StartAsync();
        await using var running = app;
        var code = await ApproveAsync(app, await app.SignedInBrowserAsync());

        Assert.Equal("invalid_grant", await ErrorOf(await TokenAsync(app, CodeGrant(code, verifier: new string('a', 43)))));
        Assert.Equal("invalid_grant", await ErrorOf(await TokenAsync(app, CodeGrant(code))));
    }

    [Fact]
    public async Task A_code_needs_the_same_redirect_address()
    {
        var (app, _) = await StartAsync();
        await using var running = app;
        var code = await ApproveAsync(app, await app.SignedInBrowserAsync());

        Assert.Equal("invalid_grant", await ErrorOf(await TokenAsync(app, CodeGrant(code, redirect: "https://vscode.dev/redirect"))));
    }

    [Fact]
    public async Task A_code_for_another_resource_is_refused()
    {
        var (app, _) = await StartAsync();
        await using var running = app;
        var code = await ApproveAsync(app, await app.SignedInBrowserAsync());

        Assert.Equal("invalid_request", await ErrorOf(await TokenAsync(app, CodeGrant(code, resource: "https://elsewhere.example/mcp"))));
    }

    [Fact]
    public async Task A_code_expires_after_60_seconds()
    {
        var (app, _) = await StartAsync();
        await using var running = app;
        var code = await ApproveAsync(app, await app.SignedInBrowserAsync());

        app.Time.Advance(TimeSpan.FromSeconds(61));

        Assert.Equal("invalid_grant", await ErrorOf(await TokenAsync(app, CodeGrant(code))));
    }

    [Fact]
    public async Task A_client_that_isnt_listed_gets_invalid_client_at_the_token_endpoint()
    {
        var (app, _) = await StartAsync();
        await using var running = app;
        var fields = CodeGrant("whatever");
        fields["client_id"] = "https://evil.example/oauth/client.json";

        Assert.Equal("invalid_client", await ErrorOf(await TokenAsync(app, fields)));
    }

    [Fact]
    public async Task An_unknown_grant_type_is_refused()
    {
        var (app, _) = await StartAsync();
        await using var running = app;
        var fields = CodeGrant("whatever");
        fields["grant_type"] = "client_credentials";

        Assert.Equal("unsupported_grant_type", await ErrorOf(await TokenAsync(app, fields)));
    }

    [Fact]
    public async Task A_refresh_token_works_once_and_returns_a_new_pair()
    {
        var (app, _) = await StartAsync();
        await using var running = app;
        var code = await ApproveAsync(app, await app.SignedInBrowserAsync());
        var (unused, firstRefresh) = await PairOf(await TokenAsync(app, CodeGrant(code)));
        var grant = new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = firstRefresh,
            ["client_id"] = FakeMetadataHandler.ClientId,
            ["resource"] = Resource,
        };

        var (newAccess, newRefresh) = await PairOf(await TokenAsync(app, grant));

        Assert.NotEqual(firstRefresh, newRefresh);
        Assert.Equal(HttpStatusCode.OK, (await CallMcpAsync(app, newAccess)).StatusCode);
        Assert.Equal("invalid_grant", await ErrorOf(await TokenAsync(app, grant)));
    }

    [Fact]
    public async Task An_access_token_expires_after_an_hour_and_never_opens_the_api()
    {
        var (app, _) = await StartAsync();
        await using var running = app;
        var code = await ApproveAsync(app, await app.SignedInBrowserAsync());
        var (access, refresh) = await PairOf(await TokenAsync(app, CodeGrant(code)));

        var api = new HttpRequestMessage(HttpMethod.Get, "/api/session");
        api.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client(app).SendAsync(api)).StatusCode);

        // A refresh token can't call /mcp.
        Assert.Equal(HttpStatusCode.Unauthorized, (await CallMcpAsync(app, refresh)).StatusCode);

        app.Time.Advance(TimeSpan.FromMinutes(61));
        Assert.Equal(HttpStatusCode.Unauthorized, (await CallMcpAsync(app, access)).StatusCode);
    }

    [Fact]
    public async Task Resetting_the_password_revokes_every_token()
    {
        var (app, _) = await StartAsync();
        await using var running = app;
        var code = await ApproveAsync(app, await app.SignedInBrowserAsync());
        var (access, unusedRefresh) = await PairOf(await TokenAsync(app, CodeGrant(code)));

        await app.WithServicesAsync(services => services.GetRequiredService<AuthService>().ResetPasswordAsync("another long password", "another long password"));

        Assert.Equal(HttpStatusCode.Unauthorized, (await CallMcpAsync(app, access)).StatusCode);
        Assert.Equal(0, await app.WithDbAsync(db => Task.FromResult(db.OAuthTokens.Count())));
    }

    [Fact]
    public async Task The_static_token_still_works()
    {
        var (app, _) = await StartAsync();
        await using var running = app;

        Assert.Equal(HttpStatusCode.OK, (await CallMcpAsync(app, Token)).StatusCode);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("https://evil.example/")]
    [InlineData("//evil.example/oauth/authorize?x")]
    public async Task Sign_in_ignores_a_return_to_anywhere_but_the_authorize_screen(string returnTo)
    {
        var (app, _) = await StartAsync();
        await using var running = app;
        await app.SignedInBrowserAsync();
        var browser = app.NewBrowser();
        await browser.GetAsync("/sign-in?return=" + Uri.EscapeDataString(returnTo));

        var response = await browser.PostAsync("/sign-in", new() { ["password"] = TestApp.Password, ["return"] = returnTo });

        Assert.Equal("/", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task The_guarded_transport_refuses_a_host_that_resolves_to_loopback()
    {
        var source = new ClientMetadataSource(
            ClientMetadataTransport.Guarded(),
            new ServerSettings(Path.GetTempPath(), mcpToken: Token, mcpOAuthClients: ["https://localhost:1/client.json"]),
            TimeProvider.System,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ClientMetadataSource>.Instance);

        var lookup = await source.GetAsync("https://localhost:1/client.json", CancellationToken.None);

        Assert.Null(lookup.Metadata);
        Assert.Equal("The client's metadata couldn't be fetched.", lookup.Problem);
    }

    private static (ServerSettings? Settings, IReadOnlyList<string> Problems) Load(string? clients) =>
        ServerSettings.Load(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["IMMICH_URL"] = "http://immich_server:2283",
                ["IMMICH_API_KEY"] = "abc",
                ["MCP_TOKEN"] = Token,
                ["MCP_OAUTH_CLIENTS"] = clients,
            }).Build(),
            requireImmich: true);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Unset_oauth_clients_mean_vs_code_alone(string? value)
    {
        var (settings, problems) = Load(value);

        Assert.Empty(problems);
        Assert.Equal([ServerSettings.DefaultMcpOAuthClient], settings!.McpOAuthClients);
        Assert.True(settings.McpOAuthEnabled);
    }

    [Theory]
    [InlineData("none")]
    [InlineData(" NONE ")]
    public void None_turns_oauth_off_and_keeps_mcp_on(string value)
    {
        var (settings, problems) = Load(value);

        Assert.Empty(problems);
        Assert.False(settings!.McpOAuthEnabled);
        Assert.True(settings.McpEnabled);
    }

    [Fact]
    public void A_list_of_clients_is_read_in_order_without_repeats()
    {
        var (settings, _) = Load("https://vscode.dev/oauth/client-metadata.json, https://example.com/client.json,https://example.com/client.json");

        Assert.Equal(["https://vscode.dev/oauth/client-metadata.json", "https://example.com/client.json"], settings!.McpOAuthClients);
    }

    [Fact]
    public void A_client_that_isnt_an_https_address_with_a_path_stops_startup()
    {
        var (settings, problems) = Load("http://example.com/client.json");

        Assert.Null(settings);
        Assert.Contains("MCP_OAUTH_CLIENTS", Assert.Single(problems), StringComparison.Ordinal);
    }
}

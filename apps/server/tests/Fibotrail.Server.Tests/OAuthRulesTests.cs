using System.Net;
using Fibotrail.Server.OAuth;

namespace Fibotrail.Server.Tests;

/// <summary>The pure OAuth rules. See docs/specs/mcp-oauth.md.</summary>
public class OAuthRulesTests
{
    // The example in RFC 7636, appendix B.
    private const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    private const string Challenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";

    private const string ClientId = "https://vscode.dev/oauth/client-metadata.json";

    [Fact]
    public void The_rfc_7636_verifier_matches_its_challenge_and_another_does_not()
    {
        Assert.True(OAuthRules.VerifierMatches(Verifier, Challenge));
        Assert.False(OAuthRules.VerifierMatches(Verifier[..^1] + "Y", Challenge));
        Assert.False(OAuthRules.VerifierMatches(Challenge, Challenge));
        Assert.False(OAuthRules.VerifierMatches(null, Challenge));
    }

    [Theory]
    [InlineData(43, true)]
    [InlineData(128, true)]
    [InlineData(42, false)]
    [InlineData(129, false)]
    public void A_pkce_value_is_43_to_128_characters(int length, bool valid)
    {
        Assert.Equal(valid, OAuthRules.IsPkceValue(new string('a', length)));
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("has+plus")]
    [InlineData("has/slash")]
    [InlineData("has=equals")]
    public void A_pkce_value_holds_only_unreserved_characters(string bad)
    {
        Assert.False(OAuthRules.IsPkceValue(bad.PadRight(43, 'a')));
        Assert.True(OAuthRules.IsPkceValue("aZ0-._~".PadRight(43, 'a')));
    }

    private const string VsCodeDocument = """
        {
          "client_id": "https://vscode.dev/oauth/client-metadata.json",
          "client_name": "Visual Studio Code",
          "redirect_uris": ["http://127.0.0.1:33418/", "https://vscode.dev/redirect"],
          "grant_types": ["authorization_code", "refresh_token", "urn:ietf:params:oauth:grant-type:device_code"],
          "token_endpoint_auth_method": "none",
          "application_type": "native"
        }
        """;

    [Fact]
    public void VS_codes_document_passes_with_its_name_and_redirects()
    {
        var (metadata, problem) = OAuthRules.ParseClientMetadata(ClientId, VsCodeDocument);

        Assert.Null(problem);
        Assert.Equal("Visual Studio Code", metadata!.Name);
        Assert.Equal(["http://127.0.0.1:33418/", "https://vscode.dev/redirect"], metadata.RedirectUris);
    }

    [Theory]
    [InlineData("not json", "valid JSON")]
    [InlineData("[]", "JSON object")]
    [InlineData("""{"client_id":"https://evil.example/doc.json","client_name":"X","redirect_uris":["https://a/"]}""", "client_id")]
    [InlineData("""{"client_name":"X","redirect_uris":["https://a/"]}""", "client_id")]
    [InlineData("""{"client_id":"https://vscode.dev/oauth/client-metadata.json","redirect_uris":["https://a/"]}""", "client_name")]
    [InlineData("""{"client_id":"https://vscode.dev/oauth/client-metadata.json","client_name":"  ","redirect_uris":["https://a/"]}""", "client_name")]
    [InlineData("""{"client_id":"https://vscode.dev/oauth/client-metadata.json","client_name":"X"}""", "redirect_uris")]
    [InlineData("""{"client_id":"https://vscode.dev/oauth/client-metadata.json","client_name":"X","redirect_uris":[]}""", "redirect_uris")]
    [InlineData("""{"client_id":"https://vscode.dev/oauth/client-metadata.json","client_name":"X","redirect_uris":[7]}""", "redirect_uris")]
    [InlineData("""{"client_id":"https://vscode.dev/oauth/client-metadata.json","client_name":"X","redirect_uris":["https://a/"],"token_endpoint_auth_method":"client_secret_basic"}""", "client secret")]
    public void A_document_that_breaks_a_rule_is_refused_with_the_reason(string body, string reasonPart)
    {
        var (metadata, problem) = OAuthRules.ParseClientMetadata(ClientId, body);

        Assert.Null(metadata);
        Assert.Contains(reasonPart, problem, StringComparison.Ordinal);
        Assert.DoesNotContain("evil", problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("10.1.2.3")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.255")]
    [InlineData("192.168.1.20")]
    [InlineData("169.254.169.254")]
    [InlineData("100.64.0.1")]
    [InlineData("0.0.0.0")]
    [InlineData("224.0.0.1")]
    [InlineData("::1")]
    [InlineData("fe80::1")]
    [InlineData("fd00::1")]
    [InlineData("::ffff:192.168.1.1")]
    [InlineData("ff02::1")]
    public void A_private_or_local_address_is_refused(string address)
    {
        Assert.False(OAuthRules.IsPublicAddress(IPAddress.Parse(address)));
    }

    [Theory]
    [InlineData("13.107.42.14")]
    [InlineData("172.32.0.1")]
    [InlineData("8.8.8.8")]
    [InlineData("2606:4700::1111")]
    public void A_public_address_is_allowed(string address)
    {
        Assert.True(OAuthRules.IsPublicAddress(IPAddress.Parse(address)));
    }

    [Theory]
    [InlineData(ClientId, true)]
    [InlineData("http://vscode.dev/oauth/client-metadata.json", false)]
    [InlineData("https://vscode.dev/", false)]
    [InlineData("https://vscode.dev", false)]
    [InlineData("https://user@vscode.dev/x.json", false)]
    [InlineData("https://vscode.dev/x.json#part", false)]
    [InlineData("not a url", false)]
    public void A_client_id_is_an_https_url_with_a_path(string value, bool valid)
    {
        Assert.Equal(valid, OAuthRules.IsClientIdUrl(value));
    }

    [Theory]
    [InlineData("http://127.0.0.1:33418/", true)]
    [InlineData("http://localhost:8080/cb", true)]
    [InlineData("http://[::1]:8080/", true)]
    [InlineData("https://vscode.dev/redirect", false)]
    public void A_loopback_redirect_is_recognized_for_the_warning(string redirect, bool loopback)
    {
        Assert.Equal(loopback, OAuthRules.IsLoopbackRedirect(redirect));
    }

    [Fact]
    public void A_cached_document_lasts_its_max_age_at_most_a_day_and_five_minutes_without_one()
    {
        Assert.Equal(TimeSpan.FromMinutes(5), OAuthRules.CacheLifetime(null));
        Assert.Equal(TimeSpan.FromHours(1), OAuthRules.CacheLifetime(TimeSpan.FromHours(1)));
        Assert.Equal(TimeSpan.FromHours(24), OAuthRules.CacheLifetime(TimeSpan.FromDays(30)));
        Assert.Equal(TimeSpan.Zero, OAuthRules.CacheLifetime(TimeSpan.Zero));
    }

    [Theory]
    [InlineData("/oauth/authorize?client_id=x", true)]
    [InlineData("/oauth/authorize", false)]
    [InlineData("/", false)]
    [InlineData("//evil.example/oauth/authorize?x", false)]
    [InlineData("https://evil.example/oauth/authorize?x", false)]
    [InlineData("/oauth/authorize?x=\\evil", false)]
    [InlineData("/oauth/authorize?x=\nSet-Cookie", false)]
    [InlineData(null, false)]
    public void Sign_in_returns_only_to_the_authorize_screen(string? value, bool allowed)
    {
        Assert.Equal(allowed, OAuthRules.IsSignInReturn(value));
    }

    [Fact]
    public void A_secret_is_43_url_safe_characters_and_its_hash_holds_none_of_it()
    {
        var secret = OAuthRules.NewSecret();

        Assert.Equal(43, secret.Length);
        Assert.True(OAuthRules.IsPkceValue(secret));
        Assert.NotEqual(secret, OAuthRules.NewSecret());
        Assert.DoesNotContain(secret, OAuthRules.Hash(secret), StringComparison.Ordinal);
        Assert.Equal(OAuthRules.Hash(secret), OAuthRules.Hash(secret));
    }

    [Fact]
    public void Query_fields_are_escaped_added_after_an_existing_query_and_a_null_is_left_out()
    {
        Assert.Equal(
            "http://127.0.0.1:33418/?code=a%2Bb&iss=https%3A%2F%2Ftrips.example.com",
            OAuthRules.WithQuery("http://127.0.0.1:33418/", [new("code", "a+b"), new("state", null), new("iss", "https://trips.example.com")]));
        Assert.Equal("https://x/cb?keep=1&error=access_denied", OAuthRules.WithQuery("https://x/cb?keep=1", [new("error", "access_denied")]));
    }
}

using System.Text.Encodings.Web;
using System.Text.Json.Nodes;
using Fibotrail.Server.Mcp;
using Fibotrail.Server.Web;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.Extensions.Primitives;

namespace Fibotrail.Server.OAuth;

/// <summary>
/// Fibotrail's OAuth server for the MCP route: discovery, the authorize screen, and the token
/// endpoint. Off, and answering 404, unless <see cref="ServerSettings.McpOAuthEnabled"/>. See ADR-027
/// and docs/specs/mcp-oauth.md.
/// </summary>
public static class OAuthRoutes
{
    public const string ProtectedResourcePath = "/.well-known/oauth-protected-resource";
    public const string AuthorizationServerPath = "/.well-known/oauth-authorization-server";
    public const string AuthorizePath = "/oauth/authorize";
    public const string TokenPath = "/oauth/token";

    /// <summary>The fields an authorize request carries, in the order the consent form repeats them.</summary>
    private static readonly string[] AuthorizeFields =
        ["response_type", "client_id", "redirect_uri", "code_challenge", "code_challenge_method", "resource", "scope", "state"];

    /// <summary>The scopes a client may ask for. <c>offline_access</c> is accepted, and refresh tokens are issued either way.</summary>
    private static readonly string[] AllowedScopes = [OAuthRules.Scope, "offline_access"];

    /// <summary>The scheme and host this request reached. It is the issuer.</summary>
    public static string Origin(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return $"{request.Scheme}://{request.Host.Value}";
    }

    /// <summary>The MCP route's address, which every token is bound to.</summary>
    public static string Resource(HttpRequest request) => Origin(request) + McpEndpoint.Route;

    /// <summary>The <c>WWW-Authenticate</c> value of a 401 from <c>/mcp</c> when OAuth is on.</summary>
    public static string Challenge(HttpRequest request) =>
        $"Bearer resource_metadata=\"{Origin(request)}{ProtectedResourcePath}{McpEndpoint.Route}\", scope=\"{OAuthRules.Scope}\"";

    /// <summary>
    /// Answers the metadata documents and the token endpoint before the session and anti-forgery
    /// checks: a client calls them with no cookie. Call before the <c>/.well-known</c> 404.
    /// </summary>
    public static void UseOAuth(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.Map(ProtectedResourcePath, branch => branch.Run(WriteProtectedResourceAsync));
        app.Map(AuthorizationServerPath, branch => branch.Run(WriteAuthorizationServerAsync));
        app.Map(TokenPath, branch => branch.Run(TokenAsync));
    }

    /// <summary>Maps the authorize screen. It is a browser page that uses the web session.</summary>
    public static void MapOAuthRoutes(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.MapGet(AuthorizePath, ShowAuthorizeAsync).AllowAnonymous();
        app.MapPost(AuthorizePath, (Delegate)AuthorizeAsync);
    }

    private static Task WriteProtectedResourceAsync(HttpContext context)
    {
        // Both the root document and the one for /mcp (RFC 9728 path insertion) are served.
        var path = context.Request.Path.Value;
        if (!Enabled(context) || !HttpMethods.IsGet(context.Request.Method) || (path is { Length: > 0 } && path != McpEndpoint.Route))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }

        var origin = Origin(context.Request);
        return WriteJsonAsync(context.Response, StatusCodes.Status200OK, new JsonObject
        {
            ["resource"] = origin + McpEndpoint.Route,
            ["authorization_servers"] = new JsonArray(origin),
            ["scopes_supported"] = new JsonArray(OAuthRules.Scope),
            ["bearer_methods_supported"] = new JsonArray("header"),
        });
    }

    private static Task WriteAuthorizationServerAsync(HttpContext context)
    {
        if (!Enabled(context) || !HttpMethods.IsGet(context.Request.Method) || context.Request.Path.HasValue)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }

        var origin = Origin(context.Request);
        return WriteJsonAsync(context.Response, StatusCodes.Status200OK, new JsonObject
        {
            ["issuer"] = origin,
            ["authorization_endpoint"] = origin + AuthorizePath,
            ["token_endpoint"] = origin + TokenPath,
            ["scopes_supported"] = new JsonArray(OAuthRules.Scope),
            ["response_types_supported"] = new JsonArray("code"),
            ["grant_types_supported"] = new JsonArray("authorization_code", "refresh_token"),
            ["code_challenge_methods_supported"] = new JsonArray("S256"),
            ["token_endpoint_auth_methods_supported"] = new JsonArray("none"),
            ["client_id_metadata_document_supported"] = true,
            ["authorization_response_iss_parameter_supported"] = true,
        });
    }

    /// <summary>What an authorize request comes to: an error screen, a redirect back to the client, or a checked request.</summary>
    private sealed record AuthorizeCheck(string? ErrorPage, string? ErrorRedirect, ClientMetadata? Client, Dictionary<string, string> Fields);

    /// <summary>
    /// Checks an authorize request in the spec's order. A problem with the client or its redirect
    /// address shows an error screen, because the address isn't trusted yet. Any later problem goes
    /// back to the client as an OAuth error.
    /// </summary>
    private static async Task<AuthorizeCheck> CheckAsync(HttpContext context, Func<string, string?> read)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in AuthorizeFields)
        {
            if (read(name) is { } value) fields[name] = value;
        }

        var clients = context.RequestServices.GetRequiredService<ClientMetadataSource>();
        var lookup = await clients.GetAsync(fields.GetValueOrDefault("client_id"), context.RequestAborted);
        if (lookup.Metadata is not { } client)
        {
            return new AuthorizeCheck(lookup.Problem, null, null, fields);
        }

        var redirect = fields.GetValueOrDefault("redirect_uri");
        if (redirect is null || !client.RedirectUris.Contains(redirect, StringComparer.Ordinal))
        {
            return new AuthorizeCheck("The redirect address isn't one that the app lists in its metadata.", null, client, fields);
        }

        if (!Uri.TryCreate(redirect, UriKind.Absolute, out var redirectUri) || (redirectUri.Scheme != Uri.UriSchemeHttp && redirectUri.Scheme != Uri.UriSchemeHttps))
        {
            return new AuthorizeCheck("The app's redirect address isn't a web address, and Fibotrail supports only web addresses.", null, client, fields);
        }

        string? error = null;
        if (fields.GetValueOrDefault("response_type") != "code")
        {
            error = "unsupported_response_type";
        }
        else if (!OAuthRules.IsPkceValue(fields.GetValueOrDefault("code_challenge"))
            || fields.GetValueOrDefault("code_challenge_method") != "S256"
            || fields.GetValueOrDefault("resource") != Resource(context.Request))
        {
            error = "invalid_request";
        }
        else if (fields.GetValueOrDefault("scope") is { } scope
            && scope.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(part => !AllowedScopes.Contains(part, StringComparer.Ordinal)))
        {
            error = "invalid_scope";
        }

        return error is null
            ? new AuthorizeCheck(null, null, client, fields)
            : new AuthorizeCheck(null, ErrorRedirect(context.Request, redirect, error, fields.GetValueOrDefault("state")), client, fields);
    }

    private static string ErrorRedirect(HttpRequest request, string redirectUri, string error, string? state) =>
        OAuthRules.WithQuery(redirectUri, [new("error", error), new("state", state), new("iss", Origin(request))]);

    private static async Task<IResult> ShowAuthorizeAsync(HttpContext context, IAntiforgery antiforgery)
    {
        if (!Enabled(context)) return Results.NotFound();

        // A field given twice is ambiguous, so it counts as missing.
        var query = context.Request.Query;
        var check = await CheckAsync(context, name => query[name] is { Count: 1 } value ? value.ToString() : null);
        if (check.ErrorPage is { } problem) return HtmlResults.Html(Pages.OAuthError(problem), StatusCodes.Status400BadRequest);
        if (check.ErrorRedirect is { } redirect) return Results.Redirect(redirect);

        if (context.User.Identity?.IsAuthenticated != true)
        {
            var back = context.Request.Path + context.Request.QueryString;
            return Results.Redirect("/sign-in?return=" + Uri.EscapeDataString(back));
        }

        return ConsentPage(context, antiforgery, check);
    }

    private static async Task<IResult> AuthorizeAsync(HttpContext context)
    {
        if (!Enabled(context)) return Results.NotFound();

        var form = await context.Request.ReadFormAsync(context.RequestAborted);
        var check = await CheckAsync(context, name => form[name] is { Count: 1 } value ? value.ToString() : null);
        if (check.ErrorPage is { } problem) return HtmlResults.Html(Pages.OAuthError(problem), StatusCodes.Status400BadRequest);
        if (check.ErrorRedirect is { } redirect) return Results.Redirect(redirect);

        var fields = check.Fields;
        var redirectUri = fields["redirect_uri"];
        var state = fields.GetValueOrDefault("state");
        if (form["decision"] != "allow")
        {
            return Results.Redirect(ErrorRedirect(context.Request, redirectUri, "access_denied", state));
        }

        var store = context.RequestServices.GetRequiredService<OAuthStore>();
        var code = await store.CreateCodeAsync(check.Client!.ClientId, redirectUri, fields["code_challenge"], fields["resource"], context.RequestAborted);
        return Results.Redirect(OAuthRules.WithQuery(redirectUri, [new("code", code), new("state", state), new("iss", Origin(context.Request))]));
    }

    private static IResult ConsentPage(HttpContext context, IAntiforgery antiforgery, AuthorizeCheck check)
    {
        var client = check.Client!;
        var redirect = new Uri(check.Fields["redirect_uri"]);
        var tokens = antiforgery.GetAndStoreTokens(context);
        var csrf = $"<input type=\"hidden\" name=\"{tokens.FormFieldName}\" value=\"{HtmlEncoder.Default.Encode(tokens.RequestToken ?? string.Empty)}\">";

        // A browser applies form-action to the redirect after the post, and that redirect leaves
        // this origin. The redirect's origin is a URI authority, which holds no space or semicolon.
        var redirectOrigin = $"{redirect.Scheme}://{redirect.Authority}";
        context.Response.Headers.ContentSecurityPolicy = SecurityHeadersMiddleware.ContentSecurityPolicy
            .Replace("form-action 'self'", $"form-action 'self' {redirectOrigin}", StringComparison.Ordinal);

        var page = Pages.Consent(csrf, client.Name, redirect.Authority, OAuthRules.IsLoopbackRedirect(redirect.OriginalString), check.Fields);
        return HtmlResults.Html(page);
    }

    private static async Task TokenAsync(HttpContext context)
    {
        var response = context.Response;
        if (!Enabled(context) || context.Request.Path.HasValue)
        {
            response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (!HttpMethods.IsPost(context.Request.Method))
        {
            response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            response.Headers.Allow = "POST";
            return;
        }

        var limiter = context.RequestServices.GetRequiredService<McpRateLimiter>();
        if (!limiter.TryAcquire(out var retryAfter))
        {
            response.StatusCode = StatusCodes.Status429TooManyRequests;
            response.Headers.RetryAfter = retryAfter.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return;
        }

        if (!context.Request.HasFormContentType || context.Request.ContentLength > OAuthRules.MaxMetadataBytes)
        {
            await WriteTokenErrorAsync(response, "invalid_request");
            return;
        }

        var form = await context.Request.ReadFormAsync(context.RequestAborted);
        string? Field(string name) => form[name] is { Count: 1 } value ? value.ToString() : null;

        var settings = context.RequestServices.GetRequiredService<ServerSettings>();
        var clientId = Field("client_id");
        if (clientId is null || !settings.McpOAuthClients.Contains(clientId, StringComparer.Ordinal))
        {
            await WriteTokenErrorAsync(response, "invalid_client");
            return;
        }

        var resource = Field("resource");
        if (resource != Resource(context.Request))
        {
            await WriteTokenErrorAsync(response, "invalid_request");
            return;
        }

        var store = context.RequestServices.GetRequiredService<OAuthStore>();
        TokenPair? pair;
        switch (Field("grant_type"))
        {
            case "authorization_code":
                if (Field("code") is not { } code || Field("redirect_uri") is not { } redirectUri || Field("code_verifier") is not { } verifier)
                {
                    await WriteTokenErrorAsync(response, "invalid_request");
                    return;
                }

                pair = await store.RedeemCodeAsync(code, clientId, redirectUri, verifier, resource, context.RequestAborted);
                break;
            case "refresh_token":
                if (Field("refresh_token") is not { } refresh)
                {
                    await WriteTokenErrorAsync(response, "invalid_request");
                    return;
                }

                pair = await store.RefreshAsync(refresh, clientId, resource, context.RequestAborted);
                break;
            default:
                await WriteTokenErrorAsync(response, "unsupported_grant_type");
                return;
        }

        if (pair is null)
        {
            await WriteTokenErrorAsync(response, "invalid_grant");
            return;
        }

        response.Headers.CacheControl = "no-store";
        response.Headers.Pragma = "no-cache";
        await WriteJsonAsync(response, StatusCodes.Status200OK, new JsonObject
        {
            ["access_token"] = pair.AccessToken,
            ["token_type"] = "Bearer",
            ["expires_in"] = (int)OAuthStore.AccessLifetime.TotalSeconds,
            ["refresh_token"] = pair.RefreshToken,
            ["scope"] = OAuthRules.Scope,
        });
    }

    private static Task WriteTokenErrorAsync(HttpResponse response, string error)
    {
        response.Headers.CacheControl = "no-store";
        return WriteJsonAsync(response, StatusCodes.Status400BadRequest, new JsonObject { ["error"] = error });
    }

    private static Task WriteJsonAsync(HttpResponse response, int status, JsonObject body)
    {
        response.StatusCode = status;
        response.ContentType = "application/json";
        return response.WriteAsync(body.ToJsonString());
    }

    private static bool Enabled(HttpContext context) =>
        context.RequestServices.GetRequiredService<ServerSettings>().McpOAuthEnabled;

    /// <summary>The bearer token of an <c>Authorization</c> header, or null.</summary>
    public static string? BearerToken(StringValues header)
    {
        const string Prefix = "Bearer ";
        var value = header.ToString();
        return value.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) && value.Length > Prefix.Length ? value[Prefix.Length..].Trim() : null;
    }
}

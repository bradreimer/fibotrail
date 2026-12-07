using Fibotrail.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace Fibotrail.Server.OAuth;

/// <summary>A new access and refresh token. Shown to the client once, and kept only as hashes.</summary>
public sealed record TokenPair(string AccessToken, string RefreshToken);

/// <summary>
/// The authorization codes and tokens of the MCP route, kept as SHA-256 hashes. See
/// docs/specs/mcp-oauth.md#tokens.
/// </summary>
public sealed class OAuthStore(FibotrailDbContext db, TimeProvider time)
{
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan AccessLifetime = TimeSpan.FromHours(1);
    public static readonly TimeSpan RefreshLifetime = TimeSpan.FromDays(30);

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    /// <summary>Makes a code for an approved request, good once for 60 seconds.</summary>
    public async Task<string> CreateCodeAsync(string clientId, string redirectUri, string codeChallenge, string resource, CancellationToken cancellationToken)
    {
        var code = OAuthRules.NewSecret();
        await db.OAuthCodes.Where(row => row.ExpiresAt <= Now).ExecuteDeleteAsync(cancellationToken);
        db.OAuthCodes.Add(new OAuthCode
        {
            CodeHash = OAuthRules.Hash(code),
            ClientId = clientId,
            RedirectUri = redirectUri,
            CodeChallenge = codeChallenge,
            Resource = resource,
            ExpiresAt = Now + CodeLifetime,
        });
        await db.SaveChangesAsync(cancellationToken);
        return code;
    }

    /// <summary>
    /// Spends a code and returns a token pair when everything matches. The code is spent by its first
    /// use, right or wrong, so a stolen code can't be tried twice.
    /// </summary>
    public async Task<TokenPair?> RedeemCodeAsync(string code, string clientId, string redirectUri, string verifier, string resource, CancellationToken cancellationToken)
    {
        var hash = OAuthRules.Hash(code);
        var row = await db.OAuthCodes.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.CodeHash == hash, cancellationToken);

        // Only the request that deletes the row may use it, so two at once can't both win.
        if (row is null || await db.OAuthCodes.Where(candidate => candidate.Id == row.Id).ExecuteDeleteAsync(cancellationToken) == 0) return null;

        var matches = row.ExpiresAt > Now
            && row.ClientId == clientId
            && row.RedirectUri == redirectUri
            && row.Resource == resource
            && OAuthRules.VerifierMatches(verifier, row.CodeChallenge);
        return matches ? await IssueAsync(clientId, resource, cancellationToken) : null;
    }

    /// <summary>Spends a refresh token and returns a new pair, when it is live and for the same client and resource.</summary>
    public async Task<TokenPair?> RefreshAsync(string refreshToken, string clientId, string resource, CancellationToken cancellationToken)
    {
        var hash = OAuthRules.Hash(refreshToken);
        var row = await db.OAuthTokens.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.TokenHash == hash && candidate.Kind == OAuthTokenKind.Refresh, cancellationToken);
        if (row is null || await db.OAuthTokens.Where(candidate => candidate.Id == row.Id).ExecuteDeleteAsync(cancellationToken) == 0) return null;

        var matches = row.ExpiresAt > Now && row.ClientId == clientId && row.Resource == resource;
        return matches ? await IssueAsync(clientId, resource, cancellationToken) : null;
    }

    /// <summary>True for a live access token issued for this resource.</summary>
    public Task<bool> IsAccessTokenValidAsync(string token, string resource, CancellationToken cancellationToken)
    {
        var hash = OAuthRules.Hash(token);
        var now = Now;
        return db.OAuthTokens.AnyAsync(
            row => row.TokenHash == hash && row.Kind == OAuthTokenKind.Access && row.Resource == resource && row.ExpiresAt > now,
            cancellationToken);
    }

    /// <summary>Deletes every code and token, so every client must sign in again.</summary>
    public async Task RevokeAllAsync(CancellationToken cancellationToken)
    {
        await db.OAuthCodes.ExecuteDeleteAsync(cancellationToken);
        await db.OAuthTokens.ExecuteDeleteAsync(cancellationToken);
    }

    private async Task<TokenPair> IssueAsync(string clientId, string resource, CancellationToken cancellationToken)
    {
        var now = Now;
        await db.OAuthTokens.Where(row => row.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);

        var pair = new TokenPair(OAuthRules.NewSecret(), OAuthRules.NewSecret());
        db.OAuthTokens.Add(new OAuthToken { TokenHash = OAuthRules.Hash(pair.AccessToken), Kind = OAuthTokenKind.Access, ClientId = clientId, Resource = resource, CreatedAt = now, ExpiresAt = now + AccessLifetime });
        db.OAuthTokens.Add(new OAuthToken { TokenHash = OAuthRules.Hash(pair.RefreshToken), Kind = OAuthTokenKind.Refresh, ClientId = clientId, Resource = resource, CreatedAt = now, ExpiresAt = now + RefreshLifetime });
        await db.SaveChangesAsync(cancellationToken);
        return pair;
    }
}

namespace Fibotrail.Server.Hosting;

/// <summary>
/// The version and commit of the image that runs. The image sets <c>FIBOTRAIL_VERSION</c> and
/// <c>FIBOTRAIL_COMMIT</c> from its build arguments. A build from source has version "dev" and no
/// commit.
/// </summary>
/// <param name="Version">"0.8.0" for a release, "edge-" and 7 characters for a build of main, or "dev".</param>
/// <param name="Commit">The full git commit the image was built from, or null when none was recorded.</param>
public sealed record BuildInfo(string Version, string? Commit)
{
    public const string VersionVariable = "FIBOTRAIL_VERSION";
    public const string CommitVariable = "FIBOTRAIL_COMMIT";
    public const string DevVersion = "dev";

    /// <summary>Reads the two variables. An empty value counts as unset.</summary>
    public static BuildInfo From(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var version = configuration[VersionVariable] is { Length: > 0 } configured ? configured.Trim() : DevVersion;
        var commit = configuration[CommitVariable] is { Length: > 0 } sha && !string.IsNullOrWhiteSpace(sha) ? sha.Trim() : null;
        return new BuildInfo(version, commit);
    }
}

/// <summary><c>GET /api/version</c>, which the About section in Settings reads.</summary>
public static class VersionRoutes
{
    public static void MapVersionRoute(this RouteGroupBuilder api, BuildInfo build)
    {
        ArgumentNullException.ThrowIfNull(api);
        ArgumentNullException.ThrowIfNull(build);
        api.MapGet("/version", () => TypedResults.Ok(build)).WithName("GetVersion");
    }
}

namespace Fibotrail.Server;

/// <summary>
/// The settings the server reads from environment variables. See ADR-005.
/// </summary>
public sealed class ServerSettings
{
    public const string ImmichUrlVariable = "IMMICH_URL";
    public const string ImmichApiKeyVariable = "IMMICH_API_KEY";
    public const string ImmichExternalUrlVariable = "IMMICH_EXTERNAL_URL";
    public const string ImmichTimeoutVariable = "IMMICH_TIMEOUT_SECONDS";
    public const string DataDirectoryVariable = "FIBOTRAIL_DATA_DIR";
    public const string McpTokenVariable = "MCP_TOKEN";
    public const string TrailImportDirectoryVariable = "TRAIL_IMPORT_DIR";
    public const string McpOAuthClientsVariable = "MCP_OAUTH_CLIENTS";

    /// <summary>VS Code's client metadata document, the one client allowed when <c>MCP_OAUTH_CLIENTS</c> is unset.</summary>
    public const string DefaultMcpOAuthClient = "https://vscode.dev/oauth/client-metadata.json";

    /// <summary>The <c>MCP_OAUTH_CLIENTS</c> value that turns OAuth sign-in off.</summary>
    public const string McpOAuthOff = "none";
    public const string DefaultTrailImportDirectory = "/import";
    public const int MinMcpTokenLength = 32;
    public const int DefaultImmichTimeoutSeconds = 30;
    public const int MaxImmichTimeoutSeconds = 600;
    public const string DefaultDataDirectory = "/data";

    public ServerSettings(
        string dataDirectory,
        Uri? immichUrl = null,
        string? immichApiKey = null,
        Uri? immichExternalUrl = null,
        int immichTimeoutSeconds = DefaultImmichTimeoutSeconds,
        string? mcpToken = null,
        string trailImportDirectory = DefaultTrailImportDirectory,
        IReadOnlyList<string>? mcpOAuthClients = null)
    {
        McpOAuthClients = mcpOAuthClients ?? [DefaultMcpOAuthClient];
        TrailImportDirectory = trailImportDirectory;
        McpToken = string.IsNullOrWhiteSpace(mcpToken) ? null : mcpToken;
        DataDirectory = dataDirectory;
        ImmichUrl = immichUrl;
        ImmichApiKey = immichApiKey;
        ImmichExternalUrl = immichExternalUrl;
        ImmichTimeout = TimeSpan.FromSeconds(immichTimeoutSeconds);
    }

    /// <summary>The one writable folder. It holds the database, the cookie protection keys, and the GPS trails.</summary>
    public string DataDirectory { get; }

    public Uri? ImmichUrl { get; }

    /// <summary>A secret. Never log it and never send it to the browser.</summary>
    public string? ImmichApiKey { get; }

    /// <summary>The address your browser uses for Immich. Only "Open in Immich" links use it.</summary>
    public Uri? ImmichExternalUrl { get; }

    /// <summary>
    /// A secret. The bearer token of the MCP server, or null when the server is off. Never log it,
    /// return it, or send it to the browser. See ADR-018.
    /// </summary>
    public string? McpToken { get; }

    /// <summary>True when <c>MCP_TOKEN</c> is set, so <c>/mcp</c> answers.</summary>
    public bool McpEnabled => McpToken is not null;

    /// <summary>
    /// The client metadata URLs that may sign in to <c>/mcp</c> with OAuth. Empty when OAuth is off.
    /// See ADR-027 and docs/specs/mcp-oauth.md.
    /// </summary>
    public IReadOnlyList<string> McpOAuthClients { get; }

    /// <summary>True when the MCP server is on and at least one client may sign in with OAuth.</summary>
    public bool McpOAuthEnabled => McpEnabled && McpOAuthClients.Count > 0;

    /// <summary>How long one Immich request may take.</summary>
    public TimeSpan ImmichTimeout { get; }

    /// <summary>The cache of images fetched from Immich. It can be deleted at any time.</summary>
    public string ThumbnailDirectory => Path.Combine(DataDirectory, "thumbnails");

    /// <summary>
    /// The watched folder for GPX files: a read-only mount that Fibotrail lists and never writes.
    /// When it doesn't exist, the feature is off. See docs/specs/gps-trails.md#watched-folder.
    /// </summary>
    public string TrailImportDirectory { get; }

    /// <summary>The GPX files you added to trips, kept byte for byte. See docs/specs/gps-trails.md.</summary>
    public string TrailDirectory => Path.Combine(DataDirectory, "trails");

    public string DatabasePath => Path.Combine(DataDirectory, "fibotrail.db");

    public string KeysDirectory => Path.Combine(DataDirectory, "keys");

    public string ConnectionString => $"Data Source={DatabasePath}";

    /// <summary>Leaves out the key, so a logged settings object can't leak it.</summary>
    public override string ToString() => $"ServerSettings {{ DataDirectory = {DataDirectory}, ImmichUrl = {ImmichUrl} }}";

    /// <summary>
    /// Reads the settings. Returns the problems found, each naming its variable, and no settings
    /// when a problem exists.
    /// </summary>
    public static (ServerSettings? Settings, IReadOnlyList<string> Problems) Load(
        IConfiguration configuration,
        bool requireImmich)
    {
        var problems = new List<string>();
        var dataDirectory = configuration[DataDirectoryVariable];
        if (string.IsNullOrWhiteSpace(dataDirectory))
        {
            dataDirectory = DefaultDataDirectory;
        }

        Uri? immichUrl = null;
        var immichApiKey = configuration[ImmichApiKeyVariable];
        if (requireImmich)
        {
            var url = configuration[ImmichUrlVariable];
            if (string.IsNullOrWhiteSpace(url))
            {
                problems.Add($"{ImmichUrlVariable} is missing. Set it in your .env file.");
            }
            else if (!Uri.TryCreate(url, UriKind.Absolute, out immichUrl)
                || (immichUrl.Scheme != Uri.UriSchemeHttp && immichUrl.Scheme != Uri.UriSchemeHttps))
            {
                problems.Add($"{ImmichUrlVariable} isn't a web address. Use a value such as http://immich_server:2283.");
            }

            if (string.IsNullOrWhiteSpace(immichApiKey))
            {
                problems.Add($"{ImmichApiKeyVariable} is missing. Set it in your .env file.");
            }
        }

        Uri? externalUrl = null;
        var external = configuration[ImmichExternalUrlVariable];
        if (!string.IsNullOrWhiteSpace(external)
            && (!Uri.TryCreate(external, UriKind.Absolute, out externalUrl)
                || (externalUrl.Scheme != Uri.UriSchemeHttp && externalUrl.Scheme != Uri.UriSchemeHttps)))
        {
            problems.Add($"{ImmichExternalUrlVariable} isn't a web address. Use a value such as https://photos.example.com, or leave it empty.");
        }

        var timeoutSeconds = DefaultImmichTimeoutSeconds;
        var timeout = configuration[ImmichTimeoutVariable];
        if (!string.IsNullOrWhiteSpace(timeout)
            && (!int.TryParse(timeout, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out timeoutSeconds)
                || timeoutSeconds < 1
                || timeoutSeconds > MaxImmichTimeoutSeconds))
        {
            problems.Add($"{ImmichTimeoutVariable} must be a whole number from 1 to {MaxImmichTimeoutSeconds}. Use a value such as {DefaultImmichTimeoutSeconds}.");
        }

        var mcpToken = configuration[McpTokenVariable];
        if (!string.IsNullOrWhiteSpace(mcpToken) && mcpToken.Length < MinMcpTokenLength)
        {
            problems.Add($"{McpTokenVariable} must be at least {MinMcpTokenLength} characters, or empty to turn the MCP server off.");
        }

        var trailImportDirectory = configuration[TrailImportDirectoryVariable];
        if (string.IsNullOrWhiteSpace(trailImportDirectory))
        {
            trailImportDirectory = DefaultTrailImportDirectory;
        }

        var oauthClients = ReadOAuthClients(configuration[McpOAuthClientsVariable], problems);

        return problems.Count > 0
            ? (null, problems)
            : (new ServerSettings(dataDirectory, immichUrl, immichApiKey, externalUrl, timeoutSeconds, mcpToken, trailImportDirectory, oauthClients), problems);
    }

    /// <summary>
    /// Reads <c>MCP_OAUTH_CLIENTS</c>: unset or empty is VS Code alone, <c>none</c> is no client, and
    /// anything else is a comma-separated list of <c>https</c> URLs with a path.
    /// </summary>
    private static IReadOnlyList<string> ReadOAuthClients(string? value, List<string> problems)
    {
        if (string.IsNullOrWhiteSpace(value)) return [DefaultMcpOAuthClient];
        if (string.Equals(value.Trim(), McpOAuthOff, StringComparison.OrdinalIgnoreCase)) return [];

        var clients = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var client in clients.Where(client => !OAuth.OAuthRules.IsClientIdUrl(client)))
        {
            problems.Add($"{McpOAuthClientsVariable} has an entry that isn't an https address with a path: {client}. List client metadata addresses separated by commas, or use {McpOAuthOff}.");
        }

        return [.. clients.Distinct(StringComparer.Ordinal)];
    }
}

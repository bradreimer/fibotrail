using System.Security.Cryptography;
using Fibotrail.Server.Data;
using Fibotrail.Trails;
using Microsoft.EntityFrameworkCore;

namespace Fibotrail.Server.Trails;

/// <summary>
/// Reads the watched folder of GPX files and records each new file in <c>trail_import</c>, so the
/// inbox can offer it. A file is known by the SHA-256 of its bytes. The folder is only listed and
/// read, never written. Nothing is added to a trip here: that waits for your tap. See
/// docs/specs/gps-trails.md#watched-folder.
/// </summary>
public sealed class TrailImportFolder(IServiceScopeFactory scopes, ServerSettings settings, TimeProvider time) : IDisposable
{
    /// <summary>How often the folder is listed. File system events aren't reliable across Docker mounts.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);

    private static readonly EnumerationOptions AllGpxFiles = new()
    {
        RecurseSubdirectories = true,
        MatchCasing = MatchCasing.CaseInsensitive,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
    };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, (long Length, DateTime Written, string Hash)> _hashes = new(StringComparer.Ordinal);

    public void Dispose() => _gate.Dispose();

    /// <summary>True when the folder exists. When it doesn't, the import is off and nothing is shown.</summary>
    public bool Enabled => Directory.Exists(settings.TrailImportDirectory);

    /// <summary>
    /// Lists the folder and its subfolders once. A new file gets a row with its summary, or with
    /// the parser's message when it can't be used. A file seen again under another name only
    /// updates where it is. A file already kept as a trail is never offered.
    /// </summary>
    /// <returns>The number of new files.</returns>
    public async Task<int> ScanAsync(CancellationToken cancellationToken)
    {
        if (!Enabled)
        {
            return 0;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            return await ScanOnceAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>The SHA-256 of a file, as lowercase hex. A file unchanged since the last scan isn't read again.</summary>
    public string HashOf(string path)
    {
        var info = new FileInfo(path);
        lock (_hashes)
        {
            if (_hashes.TryGetValue(path, out var known) && known.Length == info.Length && known.Written == info.LastWriteTimeUtc)
            {
                return known.Hash;
            }
        }

        using var stream = File.OpenRead(path);
        var hash = Convert.ToHexStringLower(SHA256.HashData(stream));
        lock (_hashes)
        {
            _hashes[path] = (info.Length, info.LastWriteTimeUtc, hash);
        }

        return hash;
    }

    /// <summary>The full path of a file in the folder, or null when the relative path would leave it.</summary>
    public string? FullPathOf(string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        var root = Path.GetFullPath(settings.TrailImportDirectory);
        var full = Path.GetFullPath(Path.Combine(root, relativePath));
        return full.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? full : null;
    }

    private async Task<int> ScanOnceAsync(CancellationToken cancellationToken)
    {
        var root = Path.GetFullPath(settings.TrailImportDirectory);

        // The first path in name order wins, so the same file in two folders always shows the same name.
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var path in Directory.EnumerateFiles(root, "*.gpx", AllGpxFiles).Order(StringComparer.Ordinal))
        {
            string hash;
            try
            {
                hash = HashOf(path);
            }
            catch (IOException)
            {
                // Still being copied in, or gone since the listing. The next scan reads it.
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            found.TryAdd(hash, Path.GetRelativePath(root, path).Replace('\\', '/'));
        }

        var kept = KeptHashes();
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FibotrailDbContext>();
        var rows = await db.TrailImports.ToDictionaryAsync(row => row.Sha256, StringComparer.Ordinal, cancellationToken);
        var added = 0;
        foreach (var (hash, relativePath) in found)
        {
            if (rows.TryGetValue(hash, out var row))
            {
                // Renamed or moved: the same file, offered once, under the name it has now.
                row.RelativePath = relativePath;
                row.OriginalName = TrailStore.CleanName(Path.GetFileName(relativePath));

                if (row.State == TrailImportState.Waiting && kept.Contains(hash))
                {
                    row.State = TrailImportState.Added;
                }

                continue;
            }

            if (kept.Contains(hash))
            {
                // Already added from a trip page.
                continue;
            }

            db.TrailImports.Add(Read(Path.Combine(root, relativePath), hash, relativePath));
            added++;
        }

        await db.SaveChangesAsync(cancellationToken);
        return added;
    }

    private TrailImport Read(string path, string hash, string relativePath)
    {
        var row = new TrailImport
        {
            Sha256 = hash,
            RelativePath = relativePath,
            OriginalName = TrailStore.CleanName(Path.GetFileName(relativePath)),
            State = TrailImportState.Waiting,
            FoundAt = time.GetUtcNow().UtcDateTime,
        };

        if (new FileInfo(path).Length > TrailStore.MaxBytes)
        {
            row.Problem = TrailStore.TooLarge;
            return row;
        }

        using var stream = File.OpenRead(path);
        var parsed = GpxParser.Parse(stream);
        if (parsed.Trail is null)
        {
            row.Problem = parsed.Problem;
            return row;
        }

        var summary = TrailMath.Summarize(TrailMath.SplitAtGaps(parsed.Trail.Segments));
        row.StartUtc = summary.Start;
        row.EndUtc = summary.End;
        row.DistanceKm = summary.DistanceKm;
        row.MovingSeconds = (int)summary.MovingTime.TotalSeconds;
        row.PointCount = summary.PointCount;
        return row;
    }

    /// <summary>The hashes of the files kept as trails, so a file added from a trip page isn't offered.</summary>
    private HashSet<string> KeptHashes()
    {
        var hashes = new HashSet<string>(StringComparer.Ordinal);
        if (!Directory.Exists(settings.TrailDirectory))
        {
            return hashes;
        }

        foreach (var path in Directory.EnumerateFiles(settings.TrailDirectory, "*.gpx"))
        {
            try
            {
                hashes.Add(HashOf(path));
            }
            catch (IOException)
            {
                // Removed while the folder was listed.
            }
        }

        return hashes;
    }
}

/// <summary>Lists the watched folder when the server starts, then every 60 seconds.</summary>
public sealed partial class TrailImportWatcher(TrailImportFolder folder, TimeProvider time, ILogger<TrailImportWatcher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // With no folder, the import is off, and nothing is logged.
        using var timer = new PeriodicTimer(TrailImportFolder.Interval, time);
        do
        {
            try
            {
                var count = await folder.ScanAsync(stoppingToken);
                if (count > 0)
                {
                    LogFound(logger, count);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // A problem with one listing never stops the server. The next listing tries again.
                LogFailed(logger, exception.Message);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Found {Count} new GPS trail files in the import folder.")]
    private static partial void LogFound(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The import folder couldn't be read: {Message}")]
    private static partial void LogFailed(ILogger logger, string message);
}

using System.Collections.Concurrent;
using System.Security.Cryptography;
using Fibotrail.Server.Data;
using Fibotrail.Trails;
using Microsoft.EntityFrameworkCore;

namespace Fibotrail.Server.Trails;

/// <summary>
/// Lists the watched folder and records each new GPX file, known by the SHA-256 of its bytes. It
/// only reads the folder: it never writes, moves, or deletes there. One scan runs at a time, so the
/// background service and a test never record a file twice. See docs/specs/gps-trails.md#watched-folder.
/// </summary>
public sealed partial class TrailImportScanner(IServiceScopeFactory scopes, ServerSettings settings, TimeProvider time, ILogger<TrailImportScanner> logger) : IDisposable
{
    private static readonly EnumerationOptions AllGpxFiles = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        MatchCasing = MatchCasing.CaseInsensitive,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
    };

    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>The hashes of the kept trail files, by file name. A kept file never changes, so a hash never goes stale.</summary>
    private readonly ConcurrentDictionary<string, string> _keptHashes = new(StringComparer.Ordinal);

    public void Dispose() => _gate.Dispose();

    /// <summary>True when the watched folder exists. When it doesn't, the feature is off.</summary>
    public bool Enabled => Directory.Exists(settings.TrailImportDirectory);

    /// <summary>Records each GPX file in the folder that hasn't been seen before. Returns how many were new.</summary>
    public async Task<int> ScanAsync(CancellationToken cancellationToken)
    {
        if (!Enabled)
        {
            return 0;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<FibotrailDbContext>();
            var known = await db.TrailImports.ToDictionaryAsync(import => import.Sha256, StringComparer.Ordinal, cancellationToken);
            var kept = KeptHashes();
            var added = 0;
            foreach (var path in Directory.EnumerateFiles(settings.TrailImportDirectory, "*.gpx", AllGpxFiles).Order(StringComparer.Ordinal))
            {
                var relative = Path.GetRelativePath(settings.TrailImportDirectory, path).Replace('\\', '/');
                var hash = await HashAsync(path, cancellationToken);
                if (hash is null)
                {
                    continue;
                }

                if (known.TryGetValue(hash, out var seen))
                {
                    // A waiting file that moved is found at its new place.
                    if (seen.State == TrailImportState.Waiting && seen.Path != relative && !File.Exists(Path.Combine(settings.TrailImportDirectory, seen.Path)))
                    {
                        seen.Path = relative;
                    }

                    continue;
                }

                var import = Read(path, relative, hash, kept.Contains(hash));
                db.TrailImports.Add(import);
                known[hash] = import;
                if (import.State == TrailImportState.Waiting)
                {
                    added++;
                }
            }

            await db.SaveChangesAsync(cancellationToken);
            if (added > 0)
            {
                LogFound(logger, added);
            }

            return added;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// The bytes of a recorded file: at its last path when its hash still matches, or wherever in the
    /// folder a file with the same hash is now. Null when it's gone.
    /// </summary>
    public async Task<byte[]?> ReadBytesAsync(TrailImport import, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(import);
        if (!Enabled)
        {
            return null;
        }

        var last = Path.Combine(settings.TrailImportDirectory, import.Path);
        var candidates = new[] { last }.Concat(Directory.EnumerateFiles(settings.TrailImportDirectory, "*.gpx", AllGpxFiles).Where(path => path != last));
        foreach (var path in candidates)
        {
            if (!File.Exists(path) || new FileInfo(path).Length != import.SizeBytes)
            {
                continue;
            }

            byte[] bytes;
            try
            {
                bytes = await File.ReadAllBytesAsync(path, cancellationToken);
            }
            catch (IOException)
            {
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            if (Convert.ToHexStringLower(SHA256.HashData(bytes)) == import.Sha256)
            {
                return bytes;
            }
        }

        return null;
    }

    /// <summary>Parses a new file into a row. A file whose bytes are already a kept trail is recorded as added.</summary>
    private TrailImport Read(string path, string relative, string hash, bool alreadyKept)
    {
        var size = new FileInfo(path).Length;
        var import = new TrailImport
        {
            Sha256 = hash,
            Path = relative,
            SizeBytes = size,
            State = alreadyKept ? TrailImportState.Added : TrailImportState.Waiting,
            FoundAt = time.GetUtcNow().UtcDateTime,
        };
        if (alreadyKept)
        {
            return import;
        }

        if (size > TrailStore.MaxBytes)
        {
            import.Problem = TrailStore.TooLarge;
            return import;
        }

        using var stream = File.OpenRead(path);
        var parsed = GpxParser.Parse(stream);
        if (parsed.Trail is null)
        {
            import.Problem = parsed.Problem;
            return import;
        }

        var summary = TrailMath.Summarize(TrailMath.SplitAtGaps(parsed.Trail.Segments));
        import.StartUtc = summary.Start;
        import.EndUtc = summary.End;
        import.DistanceKm = Math.Round(summary.DistanceKm, 2);
        import.PointCount = summary.PointCount;
        return import;
    }

    private HashSet<string> KeptHashes()
    {
        if (!Directory.Exists(settings.TrailDirectory))
        {
            return [];
        }

        foreach (var path in Directory.EnumerateFiles(settings.TrailDirectory, "*.gpx"))
        {
            var name = Path.GetFileName(path);
            if (!_keptHashes.ContainsKey(name))
            {
                using var stream = File.OpenRead(path);
                _keptHashes[name] = Convert.ToHexStringLower(SHA256.HashData(stream));
            }
        }

        return [.. _keptHashes.Values];
    }

    /// <summary>The SHA-256 of a file, or null when it can't be read, such as while it's still being copied in.</summary>
    private static async Task<string?> HashAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = File.OpenRead(path);
            return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Found {Count} new GPS trail files in the watched folder.")]
    private static partial void LogFound(ILogger logger, int count);
}

/// <summary>Scans the watched folder when the server starts, and then every 60 seconds.</summary>
public sealed partial class TrailImportService(TrailImportScanner scanner, ILogger<TrailImportService> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await scanner.ScanAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or DbUpdateException)
            {
                LogFailed(logger, error);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading the watched folder failed. It's tried again in a minute.")]
    private static partial void LogFailed(ILogger logger, Exception error);
}

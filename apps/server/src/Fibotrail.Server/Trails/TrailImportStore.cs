using Fibotrail.Server.Data;
using Fibotrail.Trails;
using Microsoft.EntityFrameworkCore;

namespace Fibotrail.Server.Trails;

/// <summary>The trip a file from the import folder most likely belongs to.</summary>
public sealed record SuggestedTrip(int Id, string Name, DateOnly StartDate, DateOnly EndDate);

/// <summary>A file in the import folder, waiting for your tap.</summary>
/// <param name="Name">The file's name, without its folder.</param>
/// <param name="Path">Where it is, relative to the import folder.</param>
/// <param name="StartUtc">The first point's time, in UTC. Null when the file can't be used.</param>
/// <param name="Problem">Why the file can't be used, in plain words. It can only be ignored.</param>
/// <param name="Suggested">The added trip whose days overlap the trail most, or null when none does.</param>
public sealed record TrailImportInfo(
    int Id,
    string Name,
    string Path,
    DateTime? StartUtc,
    DateTime? EndUtc,
    double? DistanceKm,
    int? PointCount,
    string? Problem,
    SuggestedTrip? Suggested);

/// <summary>The files the import folder offers.</summary>
/// <param name="Enabled">False when the folder doesn't exist. The inbox then shows no GPS trails section.</param>
public sealed record TrailImportList(bool Enabled, IReadOnlyList<TrailImportInfo> Files);

/// <summary>The trip to add a file to.</summary>
public sealed record TrailImportAdd(int TripId);

/// <summary>
/// Offers the files of the import folder, and adds one to a trip or ignores it when you tap. Adding
/// goes through <see cref="TrailStore.AddAsync"/>, as an upload does, so the file is copied into
/// the data folder byte for byte. See docs/specs/gps-trails.md#watched-folder.
/// </summary>
public sealed class TrailImportStore(FibotrailDbContext db, TrailImportFolder folder, TrailStore trails)
{
    public const string Gone = "This file is no longer in the import folder.";

    public const string Changed = "This file changed since Fibotrail read it. It will be offered again within a minute.";

    public const string NotInLibrary = "Choose a trip from your library.";

    /// <summary>The files waiting for you, oldest first, each with the trip it most likely belongs to.</summary>
    public async Task<TrailImportList> ListAsync(CancellationToken cancellationToken)
    {
        if (!folder.Enabled)
        {
            return new TrailImportList(false, []);
        }

        var rows = await db.TrailImports.AsNoTracking()
            .Where(row => row.State == TrailImportState.Waiting)
            .OrderBy(row => row.FoundAt)
            .ThenBy(row => row.Id)
            .ToListAsync(cancellationToken);
        var trips = await db.Trips.AsNoTracking()
            .Where(trip => trip.Status == TripStatus.Added)
            .Select(trip => new { trip.Id, trip.Name, trip.StartDate, trip.EndDate })
            .ToListAsync(cancellationToken);
        var dates = trips.Select(trip => new TripDates(trip.Id, trip.StartDate, trip.EndDate)).ToList();

        var files = new List<TrailImportInfo>();
        foreach (var row in rows)
        {
            // A file taken out of the folder isn't offered. It comes back if it's put back.
            if (folder.FullPathOf(row.RelativePath) is not { } path || !File.Exists(path))
            {
                continue;
            }

            SuggestedTrip? suggested = null;
            if (Summary(row) is { } summary && TrailMath.SuggestTrip(summary, dates) is { } tripId)
            {
                var trip = trips.First(candidate => candidate.Id == tripId);
                suggested = new SuggestedTrip(trip.Id, trip.Name, trip.StartDate, trip.EndDate);
            }

            files.Add(new TrailImportInfo(
                row.Id,
                row.OriginalName,
                row.RelativePath,
                Utc(row.StartUtc),
                Utc(row.EndUtc),
                row.DistanceKm is { } km ? Math.Round(km, 2) : null,
                row.PointCount,
                row.Problem,
                suggested));
        }

        return new TrailImportList(true, files);
    }

    /// <summary>Adds a waiting file to an added trip. The file in the folder is only read.</summary>
    public async Task<TrailResult<TrailInfo>> AddAsync(int id, int tripId, CancellationToken cancellationToken)
    {
        var row = await db.TrailImports.FirstOrDefaultAsync(candidate => candidate.Id == id && candidate.State == TrailImportState.Waiting, cancellationToken);
        if (row is null)
        {
            return new(TrailOutcome.NotFound);
        }

        if (row.Problem is not null)
        {
            return new(TrailOutcome.Refused, Problem: row.Problem);
        }

        if (!await db.Trips.AnyAsync(trip => trip.Id == tripId && trip.Status == TripStatus.Added, cancellationToken))
        {
            return new(TrailOutcome.Refused, Problem: NotInLibrary);
        }

        if (folder.FullPathOf(row.RelativePath) is not { } path || !File.Exists(path))
        {
            return new(TrailOutcome.Refused, Problem: Gone);
        }

        var file = await File.ReadAllBytesAsync(path, cancellationToken);
        if (Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(file)) != row.Sha256)
        {
            return new(TrailOutcome.Refused, Problem: Changed);
        }

        var result = await trails.AddAsync(tripId, row.OriginalName, file, cancellationToken);
        if (result.Outcome == TrailOutcome.Done)
        {
            row.State = TrailImportState.Added;
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }

    /// <summary>Hides a file for good, whatever it's renamed to. Returns false when no waiting file has that ID.</summary>
    public async Task<bool> IgnoreAsync(int id, CancellationToken cancellationToken)
    {
        var row = await db.TrailImports.FirstOrDefaultAsync(candidate => candidate.Id == id && candidate.State == TrailImportState.Waiting, cancellationToken);
        if (row is null)
        {
            return false;
        }

        row.State = TrailImportState.Ignored;
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static TrailSummary? Summary(TrailImport row) =>
        row is { StartUtc: { } start, EndUtc: { } end }
            ? new TrailSummary(Utc(start)!.Value, Utc(end)!.Value, row.DistanceKm ?? 0, TimeSpan.FromSeconds(row.MovingSeconds ?? 0), row.PointCount ?? 0)
            : null;

    private static DateTime? Utc(DateTime? value) => value is { } time ? DateTime.SpecifyKind(time, DateTimeKind.Utc) : null;
}

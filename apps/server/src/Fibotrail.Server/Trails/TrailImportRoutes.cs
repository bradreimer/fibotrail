using Fibotrail.Server.Data;
using Fibotrail.Server.Immich;
using Fibotrail.Trails;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Fibotrail.Server.Trails;

/// <summary>A trip a file from the watched folder can be added to.</summary>
public sealed record TripChoice(int Id, string Name, DateOnly StartDate, DateOnly EndDate);

/// <summary>A file from the watched folder, waiting in the Inbox.</summary>
/// <param name="FileName">The file's name, without its folder.</param>
/// <param name="Path">Where it is in the watched folder.</param>
/// <param name="Problem">Why it can't be used, in plain words. Null for a file that can be added.</param>
/// <param name="SuggestedTrip">The added trip whose days overlap it most, or null.</param>
public sealed record TrailImportInfo(int Id, string FileName, string Path, DateTime? StartUtc, DateTime? EndUtc, double? DistanceKm, int? PointCount, string? Problem, TripChoice? SuggestedTrip);

/// <summary>The watched folder, as the Inbox shows it.</summary>
/// <param name="Enabled">False when the folder doesn't exist. Then the Inbox shows nothing for it.</param>
public sealed record TrailImportList(bool Enabled, IReadOnlyList<TrailImportInfo> Waiting);

/// <summary>The trip to add a file to.</summary>
public sealed record TrailImportAdd(int TripId);

/// <summary>The routes of the watched folder. See docs/specs/gps-trails.md#watched-folder.</summary>
public static class TrailImportRoutes
{
    public const string Gone = "This file is no longer in the import folder. Put it back, or add it from the trip page.";

    public const string NotUsable = "This file can't be added. Ignore it, or fix the file and drop it in again.";

    public const string NoSuchTrip = "Choose a trip from your library.";

    public static void MapTrailImportRoutes(this RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);

        api.MapGet("/trail-imports", async (FibotrailDbContext db, TrailImportScanner scanner, CancellationToken cancellationToken) =>
        {
            if (!scanner.Enabled)
            {
                return TypedResults.Ok(new TrailImportList(false, []));
            }

            var waiting = await db.TrailImports.AsNoTracking()
                .Where(import => import.State == TrailImportState.Waiting)
                .OrderBy(import => import.StartUtc)
                .ThenBy(import => import.Path)
                .ToListAsync(cancellationToken);
            var trips = await db.Trips.AsNoTracking()
                .Where(trip => trip.Status == TripStatus.Added)
                .Select(trip => new TripChoice(trip.Id, trip.Name, trip.StartDate, trip.EndDate))
                .ToListAsync(cancellationToken);
            return TypedResults.Ok(new TrailImportList(true, [.. waiting.Select(import => ToInfo(import, trips))]));
        }).WithName("GetTrailImports");

        api.MapPost("/trail-imports/{id:int}/add", async Task<Results<Ok<TrailInfo>, NotFound, BadRequest<ProblemDetail>>> (
            int id, TrailImportAdd request, FibotrailDbContext db, TrailImportScanner scanner, TrailStore trails, CancellationToken cancellationToken) =>
        {
            var import = await db.TrailImports.FirstOrDefaultAsync(candidate => candidate.Id == id && candidate.State == TrailImportState.Waiting, cancellationToken);
            if (import is null)
            {
                return TypedResults.NotFound();
            }

            if (import.Problem is not null)
            {
                return TypedResults.BadRequest(new ProblemDetail(NotUsable));
            }

            var bytes = await scanner.ReadBytesAsync(import, cancellationToken);
            if (bytes is null)
            {
                return TypedResults.BadRequest(new ProblemDetail(Gone));
            }

            var result = await trails.AddAsync(request.TripId, Path.GetFileName(import.Path), bytes, cancellationToken);
            if (result.Outcome != TrailOutcome.Done)
            {
                return TypedResults.BadRequest(new ProblemDetail(result.Outcome == TrailOutcome.NotFound ? NoSuchTrip : result.Problem!));
            }

            import.State = TrailImportState.Added;
            import.TrailId = result.Value!.Id;
            await db.SaveChangesAsync(cancellationToken);
            return TypedResults.Ok(result.Value);
        }).WithName("AddTrailImport");

        api.MapPost("/trail-imports/{id:int}/ignore", async Task<Results<NoContent, NotFound>> (int id, FibotrailDbContext db, CancellationToken cancellationToken) =>
        {
            var import = await db.TrailImports.FirstOrDefaultAsync(candidate => candidate.Id == id && candidate.State == TrailImportState.Waiting, cancellationToken);
            if (import is null)
            {
                return TypedResults.NotFound();
            }

            import.State = TrailImportState.Ignored;
            await db.SaveChangesAsync(cancellationToken);
            return TypedResults.NoContent();
        }).WithName("IgnoreTrailImport");
    }

    private static TrailImportInfo ToInfo(TrailImport import, IReadOnlyList<TripChoice> trips)
    {
        TripChoice? suggested = null;
        if (import is { StartUtc: { } start, EndUtc: { } end })
        {
            var summary = new TrailSummary(DateTime.SpecifyKind(start, DateTimeKind.Utc), DateTime.SpecifyKind(end, DateTimeKind.Utc), import.DistanceKm ?? 0, TimeSpan.Zero, import.PointCount ?? 0);
            var id = TrailMath.BestTrip(summary, trips.Select(trip => (trip.Id, trip.StartDate, trip.EndDate)));
            suggested = trips.FirstOrDefault(trip => trip.Id == id);
        }

        return new TrailImportInfo(
            import.Id,
            System.IO.Path.GetFileName(import.Path),
            import.Path,
            import.StartUtc is { } from ? DateTime.SpecifyKind(from, DateTimeKind.Utc) : null,
            import.EndUtc is { } to ? DateTime.SpecifyKind(to, DateTimeKind.Utc) : null,
            import.DistanceKm,
            import.PointCount,
            import.Problem,
            suggested);
    }
}

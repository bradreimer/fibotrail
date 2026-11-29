using Fibotrail.Places;
using Fibotrail.Server.Collections;
using Fibotrail.Server.Data;
using Fibotrail.Server.Immich;
using Fibotrail.Server.Stats;
using Fibotrail.Server.Trails;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Fibotrail.Server.Trips;

/// <summary>A trip in your library, as its card shows it.</summary>
/// <param name="Days">Calendar days from the first day to the last, counting both.</param>
/// <param name="Place">The main destination: the city with the most photos, or the state or country.</param>
/// <param name="Keywords">The words search matches besides the name, dates, and place: countries, cities, parks, resorts, and collections.</param>
public sealed record TripSummary(int Id, string Name, DateOnly StartDate, DateOnly EndDate, int Days, string? Place, string CoverPhotoId, IReadOnlyList<string> Keywords);

/// <summary>A new name, a new cover, or both. A value left out stays as it is.</summary>
public sealed record TripChange(string? Name = null, string? CoverPhotoId = null);

/// <summary>Put a photo on the way (true), or bring it back (false).</summary>
public sealed record OnTheWayChange(bool OnTheWay);

/// <summary>The API routes for the trips you added.</summary>
public static class TripRoutes
{
    public static void MapTripRoutes(this RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);

        // The keywords come from the stats library, so search finds a trip by the same parks and countries the collections and insights count.
        api.MapGet("/trips", async (FibotrailDbContext db, CountryFinder finder, CountryOutlinesCache outlines, CollectionCatalog catalog, CancellationToken cancellationToken) =>
        {
            var trips = await db.Trips.AsNoTracking()
                .Where(trip => trip.Status == TripStatus.Added)
                .OrderByDescending(trip => trip.StartDate)
                .ThenByDescending(trip => trip.Id)
                .ToListAsync(cancellationToken);
            var library = await StatsLibraryLoader.LoadAsync(db, finder, outlines, catalog, cancellationToken);
            var collectionOfPark = catalog.Collections
                .SelectMany(collection => collection.Places.Select(place => (place.Park.Id, collection.Name)))
                .GroupBy(pair => pair.Id, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First().Name, StringComparer.Ordinal);
            var keywords = library.KeywordsByTrip(collectionOfPark);
            return TypedResults.Ok<IReadOnlyList<TripSummary>>([.. trips.Select(trip => new TripSummary(
                trip.Id, trip.Name, trip.StartDate, trip.EndDate, trip.Days, trip.MainPlace, trip.CoverPhotoId, keywords.GetValueOrDefault(trip.Id) ?? []))]);
        }).WithName("GetTrips");

        api.MapGet("/trips/{id:int}", async Task<Results<Ok<TripDetail>, NotFound>> (int id, FibotrailDbContext db, ServerSettings settings, CollectionCatalog catalog, TrailStore trails, CancellationToken cancellationToken) =>
        {
            if (await TripPage.LoadAsync(db, settings, id, cancellationToken, catalog) is not { } trip)
            {
                return TypedResults.NotFound();
            }

            // Each park the trip visited gains the time its GPS trails spent inside it, if any.
            var numbers = await trails.NumbersAsync(id, catalog.Lookup, cancellationToken);
            var times = numbers.ParkTimes.ToDictionary(time => time.ParkId, StringComparer.Ordinal);

            // Each day gains the distance its GPS trails walked, and the stats the trip's total.
            var walked = numbers.Walked;
            var walkedOn = walked.ToDictionary(day => day.Date, day => Math.Round(day.Km, 1));
            return TypedResults.Ok(trip with
            {
                Stats = trip.Stats with { WalkedKm = walked.Count == 0 ? null : Math.Round(walked.Sum(day => day.Km), 1) },
                Days = [.. trip.Days.Select(day => walkedOn.TryGetValue(day.Date, out var km) ? day with { WalkedKm = km } : day)],
                Parks = [.. trip.Parks.Select(park => times.TryGetValue(park.Id, out var time)
                    ? park with { TrailMinutes = (int)Math.Round(time.Time.TotalMinutes), TrailDays = time.Days.Count }
                    : park)],
            });
        }).WithName("GetTrip");

        // The Hide checkbox in the photo viewer. It answers with the trip as the page shows it, after the recompute.
        api.MapPut("/photos/{id}/on-the-way", async Task<Results<Ok<TripDetail>, NotFound>> (
            string id, OnTheWayChange change, OnTheWayPhotos photos, FibotrailDbContext db, ServerSettings settings, CollectionCatalog catalog, CancellationToken cancellationToken) =>
        {
            var result = await photos.SetAsync(id, change.OnTheWay, cancellationToken);
            return result.Outcome == OnTheWayOutcome.Done && await TripPage.LoadAsync(db, settings, result.TripId!.Value, cancellationToken, catalog) is { } trip
                ? TypedResults.Ok(trip)
                : TypedResults.NotFound();
        }).WithName("SetPhotoOnTheWay");

        // Rename and Change cover. Both are decisions, so they survive every rescan. See ADR-002.
        api.MapPut("/trips/{id:int}", async Task<Results<NoContent, NotFound, BadRequest<ProblemDetail>>> (
            int id, TripChange change, TripDecisions decisions, CancellationToken cancellationToken) =>
        {
            var result = await decisions.SetDetailsAsync(id, change.Name, change.CoverPhotoId, cancellationToken);
            return result.Outcome switch
            {
                DecisionOutcome.Done => TypedResults.NoContent(),
                DecisionOutcome.NotFound => TypedResults.NotFound(),
                _ => TypedResults.BadRequest(new ProblemDetail(result.Problem!)),
            };
        }).WithName("ChangeTrip");
    }
}

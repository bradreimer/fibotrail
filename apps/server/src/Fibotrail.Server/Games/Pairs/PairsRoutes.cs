using Fibotrail.Games;
using Fibotrail.Games.Pairs;
using Fibotrail.Server.Data;
using Fibotrail.Server.Immich;
using Fibotrail.Server.Trips;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Fibotrail.Server.Games.Pairs;

/// <summary>A card of the day's deal.</summary>
/// <param name="Pair">The two cards to match share this number. It says nothing about the trip.</param>
public sealed record PairsCardView(string PhotoId, int Pair);

/// <summary>Today's deal.</summary>
/// <param name="TripsNeeded">How many more added trips with 2 photos the library needs, or 0 when there's a deal.</param>
/// <param name="Cards">The cards, row by row from the top left. No trip name or date is sent while you play.</param>
/// <param name="Result">The day's result, when it's played.</param>
public sealed record PairsPuzzleView(int Number, DateOnly Date, int TripsNeeded, IReadOnlyList<PairsCardView> Cards, PairsResultView? Result);

/// <summary>A finished game: the two card positions of each turn, in order.</summary>
public sealed record PairsResultRequest(DateOnly Date, IReadOnlyList<IReadOnlyList<int>> Turns);

/// <summary>A photo in the album.</summary>
/// <param name="ImmichUrl">The photo in Immich, at the address your browser uses. Null when IMMICH_EXTERNAL_URL is empty.</param>
public sealed record PairsPhotoView(string PhotoId, string? ImmichUrl);

/// <summary>One row of the album.</summary>
public sealed record PairsAlbumView(int TripId, string TripName, DateOnly StartDate, DateOnly EndDate, IReadOnlyList<PairsPhotoView> Photos);

/// <summary>A day's stored result, with the album and the stats after it.</summary>
/// <param name="Album">The deal's trips, by start date.</param>
/// <param name="Share">The text to paste to friends. It has no trip name, place, date, or photo.</param>
public sealed record PairsResultView(bool Solved, int Turns, string Share, IReadOnlyList<PairsAlbumView> Album, GameStats Stats);

/// <summary>The Pairs game's routes. See docs/specs/pairs-game.md.</summary>
public static class PairsRoutes
{
    /// <summary>A deal always ends solved, so a day is one try.</summary>
    private const int MaxTries = 1;

    public static readonly GameDefinition Definition = new(
        PairsPuzzle.Id,
        PairsPuzzle.Name,
        "Turn over cards to match two photos from the same trip.",
        MaxTries,
        Map);

    private static readonly ProblemDetail NoPuzzle = new("There's no puzzle today. Add at least 4 trips with 2 photos each.");
    private static readonly ProblemDetail NotSolved = new("Those turns don't solve today's puzzle.");

    private static void Map(RouteGroupBuilder game)
    {
        game.MapGet("/puzzle", async Task<Results<Ok<PairsPuzzleView>, BadRequest<ProblemDetail>>> (DateOnly date, FibotrailDbContext db, ServerSettings settings, TimeProvider time, CancellationToken cancellationToken) =>
        {
            if (!GameDates.IsToday(date, time))
            {
                return GameDates.NotToday();
            }

            var library = await GameLibraryLoader.LoadAsync(db, cancellationToken);
            if (PairsPuzzle.Create(library, date) is not { } puzzle)
            {
                return TypedResults.Ok(new PairsPuzzleView(DailySeed.PuzzleNumber(date), date, PairsPuzzle.TripsNeeded(library), [], null));
            }

            var stored = await GameResultStore.FindAsync(db, PairsPuzzle.Id, date, cancellationToken);
            var result = stored is null ? null : await ViewAsync(db, settings, puzzle, stored, cancellationToken);
            return TypedResults.Ok(new PairsPuzzleView(puzzle.Number, date, 0, Cards(puzzle), result));
        }).WithName("GetPairsPuzzle");

        game.MapPost("/results", async Task<Results<Ok<PairsResultView>, BadRequest<ProblemDetail>>> (PairsResultRequest request, FibotrailDbContext db, ServerSettings settings, TimeProvider time, CancellationToken cancellationToken) =>
        {
            if (!GameDates.IsToday(request.Date, time))
            {
                return GameDates.NotToday();
            }

            var puzzle = PairsPuzzle.Create(await GameLibraryLoader.LoadAsync(db, cancellationToken), request.Date);
            if (puzzle is null)
            {
                return TypedResults.BadRequest(NoPuzzle);
            }

            // A day already played keeps its first result, whatever this send holds.
            var stored = await GameResultStore.FindAsync(db, PairsPuzzle.Id, request.Date, cancellationToken);
            if (stored is null)
            {
                // The server replays the turns, so the browser never sends a score.
                var turns = request.Turns ?? [];
                if (!puzzle.IsSolvedBy(turns))
                {
                    return TypedResults.BadRequest(NotSolved);
                }

                stored = await GameResultStore.AddOnceAsync(db, new GameResult
                {
                    Game = PairsPuzzle.Id,
                    PuzzleDate = request.Date,
                    Solved = true,
                    Tries = 1,
                    MaxTries = MaxTries,
                    Marks = PairsPuzzle.Encode(turns),
                    PlayedAt = time.GetUtcNow().UtcDateTime,
                }, cancellationToken);
            }

            var view = await ViewAsync(db, settings, puzzle, stored, cancellationToken);

            // The share text is kept with the result, for Share today on the Games screen.
            await GameResultStore.KeepShareAsync(db, stored, view.Share, cancellationToken);
            return TypedResults.Ok(view);
        }).WithName("PostPairsResult");
    }

    private static List<PairsCardView> Cards(PairsPuzzle puzzle) =>
        [.. puzzle.Cards.Select(card => new PairsCardView(card.PhotoId, card.Pair))];

    private static async Task<PairsResultView> ViewAsync(FibotrailDbContext db, ServerSettings settings, PairsPuzzle puzzle, GameResult stored, CancellationToken cancellationToken)
    {
        var turns = PairsPuzzle.TurnsOf(stored.Marks);
        var stats = await GameResultStore.StatsAsync(db, PairsPuzzle.Id, MaxTries, puzzle.Date, cancellationToken);
        var album = puzzle.Trips
            .OrderBy(trip => trip.StartDate)
            .ThenBy(trip => trip.TripId)
            .Select(trip => new PairsAlbumView(
                trip.TripId,
                trip.TripName,
                trip.StartDate,
                trip.EndDate,
                [.. trip.PhotoIds.Select(photo => new PairsPhotoView(photo, TripPage.ImmichPhotoUrl(settings.ImmichExternalUrl, photo)))]))
            .ToList();
        return new PairsResultView(stored.Solved, turns, PairsPuzzle.ShareText(puzzle.Number, turns), album, stats);
    }
}

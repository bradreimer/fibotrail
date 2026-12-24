using System.Globalization;

namespace Fibotrail.Games.Pairs;

/// <summary>A trip in the day's deal, with its two photos.</summary>
public sealed record PairsTrip(int TripId, string TripName, DateOnly StartDate, DateOnly EndDate, IReadOnlyList<string> PhotoIds);

/// <summary>A face-down card. The two cards of a trip share a <paramref name="Pair"/> number.</summary>
public sealed record PairsCard(string PhotoId, int Pair);

/// <summary>
/// The Pairs game: two photos from each of up to six trips, shuffled face down. You turn up two at a
/// time to find the two from the same trip. Pure functions over the game library. See
/// docs/specs/pairs-game.md.
/// </summary>
/// <param name="Trips">The trips in the deal. A card's pair number is its trip's index here.</param>
/// <param name="Cards">The cards, row by row from the top left.</param>
public sealed record PairsPuzzle(DateOnly Date, int Number, IReadOnlyList<PairsTrip> Trips, IReadOnlyList<PairsCard> Cards)
{
    public const string Id = "pairs";
    public const string Name = "Pairs";
    public const int FewestTrips = 4;
    public const int MostTrips = 6;

    /// <summary>The most turns a result may hold.</summary>
    public const int MostTurns = 500;

    /// <summary>Two photos of a pair are taken at least this far apart, so they aren't near copies.</summary>
    public static readonly TimeSpan Apart = TimeSpan.FromMinutes(10);

    private const string Digits = "0123456789abcdefghijklmnopqrstuvwxyz";

    /// <summary>How many more trips with 2 photos the library needs before there's a puzzle.</summary>
    public static int TripsNeeded(GameLibrary library)
    {
        ArgumentNullException.ThrowIfNull(library);
        return Math.Max(0, FewestTrips - library.Trips.Count(trip => trip.Photos.Count >= 2));
    }

    /// <summary>The puzzle of a date, or null when too few trips have 2 photos.</summary>
    public static PairsPuzzle? Create(GameLibrary library, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(library);
        if (TripsNeeded(library) > 0)
        {
            return null;
        }

        var random = new SeededRandom(DailySeed.For(Id, date));

        // Sort first, so the picks don't depend on the order the database returned.
        var eligible = library.Trips.Where(trip => trip.Photos.Count >= 2).OrderBy(trip => trip.Id);
        var trips = random.Shuffle(eligible)
            .Take(MostTrips)
            .Select(trip => new PairsTrip(trip.Id, trip.Name, trip.StartDate, trip.EndDate, PickTwo(trip, random)))
            .ToList();
        var cards = random.Shuffle(trips.SelectMany((trip, pair) => trip.PhotoIds.Select(photo => new PairsCard(photo, pair))));
        return new PairsPuzzle(date, DailySeed.PuzzleNumber(date), trips, cards);
    }

    /// <summary>
    /// Replays the turns, each two card positions. True only when every turn takes two different
    /// cards that aren't matched yet, and every pair is matched at the end.
    /// </summary>
    public bool IsSolvedBy(IReadOnlyList<IReadOnlyList<int>> turns)
    {
        ArgumentNullException.ThrowIfNull(turns);
        if (turns.Count > MostTurns)
        {
            return false;
        }

        var matched = new HashSet<int>();
        foreach (var turn in turns)
        {
            if (turn is not [var first, var second] || first == second || !IsFaceDown(first, matched) || !IsFaceDown(second, matched))
            {
                return false;
            }

            if (Cards[first].Pair == Cards[second].Pair)
            {
                matched.Add(first);
                matched.Add(second);
            }
        }

        return matched.Count == Cards.Count;
    }

    /// <summary>The turns as stored text: two base-36 characters for each turn.</summary>
    public static string Encode(IEnumerable<IReadOnlyList<int>> turns)
    {
        ArgumentNullException.ThrowIfNull(turns);
        return string.Concat(turns.SelectMany(turn => turn).Select(card => Digits[card]));
    }

    /// <summary>The number of turns in stored marks.</summary>
    public static int TurnsOf(string marks)
    {
        ArgumentNullException.ThrowIfNull(marks);
        return marks.Length / 2;
    }

    /// <summary>The text you paste to brag. It holds no trip name, place, date, or photo.</summary>
    public static string ShareText(int puzzleNumber, int turns) =>
        string.Create(CultureInfo.InvariantCulture, $"Fibotrail {Name} #{puzzleNumber} {turns} {(turns == 1 ? "turn" : "turns")}");

    private bool IsFaceDown(int card, HashSet<int> matched) => card >= 0 && card < Cards.Count && !matched.Contains(card);

    /// <summary>
    /// Two photos from one day, at least <see cref="Apart"/> apart. A trip with no such day gives its
    /// first and last photos.
    /// </summary>
    private static IReadOnlyList<string> PickTwo(GameTrip trip, SeededRandom random)
    {
        var photos = trip.Photos.OrderBy(photo => photo.LocalTime).ThenBy(photo => photo.Id, StringComparer.Ordinal).ToList();
        List<GamePhoto> PartnersOf(GamePhoto first) =>
            [.. photos.Where(other => other.LocalTime.Date == first.LocalTime.Date && (other.LocalTime - first.LocalTime).Duration() >= Apart)];

        var firsts = photos.Where(photo => PartnersOf(photo).Count > 0).ToList();
        if (firsts.Count == 0)
        {
            return [photos[0].Id, photos[^1].Id];
        }

        var chosen = firsts[random.Next(firsts.Count)];
        var partners = PartnersOf(chosen);
        return [chosen.Id, partners[random.Next(partners.Count)].Id];
    }
}

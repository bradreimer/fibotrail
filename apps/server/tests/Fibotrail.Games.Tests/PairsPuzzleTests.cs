using Fibotrail.Games.Pairs;

namespace Fibotrail.Games.Tests;

public class PairsPuzzleTests
{
    private static readonly DateOnly Date = new(2026, 12, 24);

    /// <summary>Trips with 3 photos on one day: at 9:00, 9:01, and 12:00.</summary>
    private static GameLibrary Library(int trips) => new([.. Enumerable.Range(1, trips).Select(id =>
    {
        var day = new DateTime(2025, 1, 1, 9, 0, 0).AddMonths(id);
        return new GameTrip(id, $"Trip {id}", DateOnly.FromDateTime(day), DateOnly.FromDateTime(day), null,
            [new($"{id}-a", day), new($"{id}-b", day.AddMinutes(1)), new($"{id}-c", day.AddHours(3))]);
    })]);

    /// <summary>One turn for each pair.</summary>
    private static List<IReadOnlyList<int>> Solve(PairsPuzzle puzzle) =>
        [.. puzzle.Cards.Select((card, at) => (card.Pair, at)).GroupBy(card => card.Pair).Select(pair => (IReadOnlyList<int>)[.. pair.Select(card => card.at)])];

    [Theory]
    [InlineData(4, 8)]
    [InlineData(5, 10)]
    [InlineData(9, 12)]
    public void A_deal_has_two_photos_from_up_to_six_trips(int trips, int cards)
    {
        var puzzle = PairsPuzzle.Create(Library(trips), Date)!;

        Assert.Equal(cards, puzzle.Cards.Count);
        Assert.Equal(cards, puzzle.Cards.Select(card => card.PhotoId).Distinct().Count());
        Assert.All(puzzle.Cards.GroupBy(card => card.Pair), pair => Assert.Single(pair.Select(card => card.PhotoId.Split('-')[0]).Distinct()));
    }

    [Fact]
    public void The_two_photos_are_at_least_ten_minutes_apart()
    {
        var puzzle = PairsPuzzle.Create(Library(6), Date)!;

        // The 9:00 and 9:01 photos are too close to be a pair, so each pair holds the noon one.
        Assert.All(puzzle.Trips, trip => Assert.Contains(trip.PhotoIds, id => id.EndsWith("-c", StringComparison.Ordinal)));
    }

    [Fact]
    public void The_same_date_and_library_give_the_same_cards()
    {
        var library = Library(8);

        Assert.Equal(PairsPuzzle.Create(library, Date)!.Cards, PairsPuzzle.Create(new([.. library.Trips.Reverse()]), Date)!.Cards);
    }

    [Fact]
    public void Too_few_trips_give_no_puzzle()
    {
        Assert.Equal(1, PairsPuzzle.TripsNeeded(Library(3)));
        Assert.Null(PairsPuzzle.Create(Library(3), Date));
    }

    [Fact]
    public void Turns_must_match_every_pair_with_face_down_cards()
    {
        var puzzle = PairsPuzzle.Create(Library(6), Date)!;
        var turns = Solve(puzzle);
        IReadOnlyList<int> miss = [turns[0][0], turns[1][0]];

        Assert.True(puzzle.IsSolvedBy(turns));
        Assert.True(puzzle.IsSolvedBy([miss, .. turns]));
        Assert.False(puzzle.IsSolvedBy([.. turns.Skip(1)]));
        Assert.False(puzzle.IsSolvedBy([turns[0], .. turns]));
        Assert.False(puzzle.IsSolvedBy([[0, 0], .. turns]));
        Assert.False(puzzle.IsSolvedBy([[0, 12], .. turns]));
        Assert.False(puzzle.IsSolvedBy([.. Enumerable.Repeat(miss, PairsPuzzle.MostTurns), .. turns]));
    }

    [Fact]
    public void Stored_turns_and_the_share_text()
    {
        Assert.Equal("0b12", PairsPuzzle.Encode([[0, 11], [1, 2]]));
        Assert.Equal(2, PairsPuzzle.TurnsOf("0b12"));
        Assert.Equal("Fibotrail Pairs #40 11 turns", PairsPuzzle.ShareText(40, 11));
    }
}

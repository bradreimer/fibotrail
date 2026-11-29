namespace Fibotrail.Trails.Tests;

public class ParkTimesTests
{
    /// <summary>Park A is everything south of latitude 10, park B everything north of 20. Between them is no park.</summary>
    private static string? ParkAt(double latitude, double longitude) => latitude < 10 ? "a" : latitude > 20 ? "b" : null;

    private static readonly DateTime Noon = new(2027, 3, 15, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>A point every minute at these latitudes.</summary>
    private static List<TrailPoint> Minutes(DateTime start, params double[] latitudes) =>
        [.. latitudes.Select((latitude, index) => new TrailPoint(start.AddMinutes(index), latitude, 0))];

    private static IReadOnlyList<ParkTime> Measure(int offset, params List<TrailPoint>[] segments) =>
        ParkTimes.Measure([new OffsetTrail(1, offset, segments)], ParkAt);

    [Fact]
    public void Steps_with_both_ends_in_one_park_count_toward_it()
    {
        var time = Assert.Single(Measure(0, Minutes(Noon, 5, 5, 5, 5)));

        Assert.Equal("a", time.ParkId);
        Assert.Equal(TimeSpan.FromMinutes(3), time.Time);
        Assert.Equal([new DateOnly(2027, 3, 15)], time.Days);
    }

    [Fact]
    public void A_step_that_leaves_or_enters_a_park_doesnt_count()
    {
        // In A for 2 steps, out for 2, back in A for 1.
        var time = Assert.Single(Measure(0, Minutes(Noon, 5, 5, 5, 15, 15, 5, 5)));

        Assert.Equal(TimeSpan.FromMinutes(3), time.Time);
    }

    [Fact]
    public void A_trail_that_crosses_from_one_park_to_the_next_counts_each_only_inside_it()
    {
        var times = Measure(0, Minutes(Noon, 5, 5, 5, 25, 25));

        Assert.Equal([("a", 2), ("b", 1)], times.Select(time => (time.ParkId, (int)time.Time.TotalMinutes)));
    }

    [Fact]
    public void A_gap_between_segments_doesnt_count()
    {
        // Two segments in the same park, an hour apart.
        var time = Assert.Single(Measure(0, Minutes(Noon, 5, 5), Minutes(Noon.AddHours(1), 5, 5)));

        Assert.Equal(TimeSpan.FromMinutes(2), time.Time);
    }

    [Fact]
    public void A_step_across_local_midnight_is_split_between_the_two_days()
    {
        // 03:58 to 04:02 UTC is 23:58 to 00:02 local at −4 hours.
        var time = Assert.Single(Measure(-240, Minutes(new DateTime(2027, 3, 16, 3, 58, 0, DateTimeKind.Utc), 5, 5, 5, 5, 5)));

        Assert.Equal(TimeSpan.FromMinutes(4), time.Time);
        Assert.Equal([new DateOnly(2027, 3, 15), new DateOnly(2027, 3, 16)], time.Days);
    }

    [Fact]
    public void A_trail_in_no_park_has_no_times()
    {
        Assert.Empty(Measure(0, Minutes(Noon, 15, 15, 15)));
    }
}

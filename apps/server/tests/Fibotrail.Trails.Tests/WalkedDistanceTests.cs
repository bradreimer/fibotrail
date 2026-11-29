namespace Fibotrail.Trails.Tests;

public class WalkedDistanceTests
{
    private static readonly DateTime Morning = new(2027, 3, 15, 14, 0, 0, DateTimeKind.Utc);

    /// <summary>Points every <paramref name="seconds"/> heading north at <paramref name="kmPerHour"/>.</summary>
    private static List<TrailPoint> Move(DateTime start, int steps, double kmPerHour, int seconds = 5, double latitude = 28.4)
    {
        var degreesPerStep = kmPerHour * seconds / 3600 / SampleGpx.KmPerDegreeOfLatitude;
        return [.. Enumerable.Range(0, steps + 1).Select(index => new TrailPoint(start.AddSeconds(index * seconds), latitude + (index * degreesPerStep), -81.55))];
    }

    private static IReadOnlyList<(DateOnly Date, double Km)> Walked(int offset, params List<TrailPoint>[] segments) =>
        WalkedDistance.ByDay([new OffsetTrail(1, offset, segments)]);

    [Fact]
    public void A_walk_at_5_km_an_hour_counts_and_a_drive_at_60_doesnt()
    {
        // An hour's walk, then 20 minutes' drive: 5 km walked, 20 km driven.
        var walk = Move(Morning, 720, 5);
        var drive = Move(walk[^1].Time.AddSeconds(5), 240, 60, latitude: walk[^1].Latitude);

        var day = Assert.Single(Walked(-240, [.. walk, .. drive]));

        Assert.Equal(new DateOnly(2027, 3, 15), day.Date);
        Assert.Equal(5.0, day.Km, 1);
    }

    [Fact]
    public void Standing_still_adds_nothing()
    {
        var still = Enumerable.Range(0, 100).Select(index => new TrailPoint(Morning.AddSeconds(index * 5), 28.4, -81.55)).ToList();

        Assert.Equal(0, Assert.Single(Walked(0, still)).Km);
    }

    [Fact]
    public void A_gap_between_segments_adds_nothing()
    {
        var first = Move(Morning, 720, 5);
        var second = Move(Morning.AddMinutes(70), 720, 5, latitude: first[^1].Latitude + 0.003);

        Assert.Equal(10.0, Assert.Single(Walked(0, first, second)).Km, 1);
    }

    [Fact]
    public void A_walk_across_local_midnight_is_shared_by_time()
    {
        // 03:30 to 04:30 UTC is 23:30 to 00:30 in Orlando: 2.5 km on each day.
        var days = Walked(-240, Move(new DateTime(2027, 3, 16, 3, 30, 0, DateTimeKind.Utc), 720, 5));

        Assert.Equal([new DateOnly(2027, 3, 15), new DateOnly(2027, 3, 16)], days.Select(day => day.Date));
        Assert.Equal(2.5, days[0].Km, 1);
        Assert.Equal(2.5, days[1].Km, 1);
    }

    [Fact]
    public void Two_trails_logged_at_the_same_time_count_once_with_the_trail_that_has_more_points()
    {
        var phone = Move(Morning, 360, 5, seconds: 10);
        var logger = Move(Morning, 720, 4);
        var evening = Move(Morning.AddHours(6), 720, 5);

        var day = Assert.Single(WalkedDistance.ByDay([new OffsetTrail(1, 0, [phone]), new OffsetTrail(2, 0, [logger]), new OffsetTrail(3, 0, [evening])]));

        // The logger has more points than the phone, so its 4 km count, plus the evening's 5 km.
        Assert.Equal(9.0, day.Km, 1);
    }

    [Fact]
    public void No_trail_walks_nothing()
    {
        Assert.Empty(WalkedDistance.ByDay([]));
    }
}

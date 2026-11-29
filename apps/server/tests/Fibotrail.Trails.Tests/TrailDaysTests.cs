namespace Fibotrail.Trails.Tests;

public class TrailDaysTests
{
    private static List<TrailPoint> Hourly(DateTime start, int hours) =>
        [.. Enumerable.Range(0, hours + 1).Select(hour => new TrailPoint(start.AddHours(hour), 28.4 + (hour * 0.001), -81.55))];

    [Fact]
    public void A_trail_on_one_local_day_is_one_day()
    {
        var days = TrailDays.Split([new OffsetTrail(1, -240, [Hourly(new DateTime(2027, 3, 15, 14, 0, 0, DateTimeKind.Utc), 6)])]);

        var day = Assert.Single(days);
        Assert.Equal(new DateOnly(2027, 3, 15), day.Date);
        Assert.Equal(7, Assert.Single(day.Segments).Points.Count);
    }

    [Fact]
    public void A_segment_that_crosses_local_midnight_is_cut_there()
    {
        // 02:00 to 06:00 UTC is 22:00 to 02:00 in Orlando at -4 hours.
        var days = TrailDays.Split([new OffsetTrail(1, -240, [Hourly(new DateTime(2027, 3, 16, 2, 0, 0, DateTimeKind.Utc), 4)])]);

        Assert.Equal([new DateOnly(2027, 3, 15), new DateOnly(2027, 3, 16)], days.Select(day => day.Date));
        Assert.Equal(2, days[0].Segments.Single().Points.Count);
        Assert.Equal(3, days[1].Segments.Single().Points.Count);
    }

    [Fact]
    public void The_offset_decides_the_day_so_the_same_points_move_with_it()
    {
        var points = Hourly(new DateTime(2027, 3, 16, 2, 0, 0, DateTimeKind.Utc), 2);

        Assert.Equal(new DateOnly(2027, 3, 16), Assert.Single(TrailDays.Split([new OffsetTrail(1, 0, [points])])).Date);
        Assert.Equal(new DateOnly(2027, 3, 15), Assert.Single(TrailDays.Split([new OffsetTrail(1, -300, [points])])).Date);
    }

    [Fact]
    public void Two_trails_on_one_day_share_it_in_time_order()
    {
        var morning = Hourly(new DateTime(2027, 3, 15, 13, 0, 0, DateTimeKind.Utc), 2);
        var evening = Hourly(new DateTime(2027, 3, 15, 20, 0, 0, DateTimeKind.Utc), 2);

        var day = Assert.Single(TrailDays.Split([new OffsetTrail(2, -240, [evening]), new OffsetTrail(1, -240, [morning])]));

        Assert.Equal([1, 2], day.Segments.Select(segment => segment.TrailId));
    }

    [Fact]
    public void No_trail_has_no_days()
    {
        Assert.Empty(TrailDays.Split([]));
    }

    [Fact]
    public void Simplifying_with_times_keeps_each_kept_points_time()
    {
        var walk = SampleGpx.Walk(new DateTime(2027, 3, 15, 14, 0, 0, DateTimeKind.Utc), 20000);

        var line = TrailMath.SimplifyKeepingTimes([walk], maxPoints: 100);

        Assert.True(line.Sum(segment => segment.Count) <= 100);
        Assert.Equal(walk[0], line[0][0]);
        Assert.Equal(walk[^1], line[0][^1]);
        Assert.All(line[0], point => Assert.Contains(point, walk));
    }
}

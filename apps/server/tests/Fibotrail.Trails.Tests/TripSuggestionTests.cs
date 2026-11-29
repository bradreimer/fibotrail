namespace Fibotrail.Trails.Tests;

public class TripSuggestionTests
{
    private static TrailSummary Trail(int day, int fromHour, int toHour) =>
        new(new DateTime(2027, 3, day, fromHour, 0, 0, DateTimeKind.Utc), new DateTime(2027, 3, day, toHour, 0, 0, DateTimeKind.Utc), 5, TimeSpan.FromHours(1), 100);

    [Fact]
    public void A_trail_inside_one_trip_suggests_that_trip()
    {
        var trips = new[] { new TripDates(1, new DateOnly(2027, 1, 2), new DateOnly(2027, 1, 9)), new TripDates(2, new DateOnly(2027, 3, 15), new DateOnly(2027, 3, 18)) };

        Assert.Equal(2, TrailMath.SuggestTrip(Trail(16, 15, 23), trips));
    }

    [Fact]
    public void Of_two_overlapping_trips_the_one_sharing_more_time_is_suggested()
    {
        // The trail runs 08:00 to 20:00 UTC on March 18. Trip 1 ends on March 17, so it shares
        // only the 14-hour allowance after its last day. Trip 2 starts on March 18.
        var trips = new[] { new TripDates(1, new DateOnly(2027, 3, 10), new DateOnly(2027, 3, 17)), new TripDates(2, new DateOnly(2027, 3, 18), new DateOnly(2027, 3, 20)) };

        Assert.Equal(2, TrailMath.SuggestTrip(Trail(18, 8, 20), trips));
    }

    [Fact]
    public void A_tie_goes_to_the_shorter_trip()
    {
        var trips = new[] { new TripDates(1, new DateOnly(2027, 3, 1), new DateOnly(2027, 3, 30)), new TripDates(2, new DateOnly(2027, 3, 16), new DateOnly(2027, 3, 16)) };

        Assert.Equal(2, TrailMath.SuggestTrip(Trail(16, 15, 23), trips));
    }

    [Fact]
    public void A_trail_that_overlaps_no_trip_has_no_suggestion()
    {
        var trips = new[] { new TripDates(1, new DateOnly(2027, 1, 2), new DateOnly(2027, 1, 9)) };

        Assert.Null(TrailMath.SuggestTrip(Trail(16, 15, 23), trips));
        Assert.Null(TrailMath.SuggestTrip(Trail(16, 15, 23), []));
    }

    [Fact]
    public void The_overlap_is_cut_to_the_trips_days_and_their_allowance()
    {
        var overlap = TrailMath.OverlapWith(Trail(16, 0, 12), new DateOnly(2027, 3, 18), new DateOnly(2027, 3, 18));

        // March 18 minus 14 hours is 10:00 UTC on March 17, after the trail ends.
        Assert.Equal(TimeSpan.Zero, overlap);
        Assert.Equal(TimeSpan.FromHours(12), TrailMath.OverlapWith(Trail(16, 0, 12), new DateOnly(2027, 3, 16), new DateOnly(2027, 3, 16)));
    }
}

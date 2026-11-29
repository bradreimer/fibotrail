namespace Fibotrail.Trails.Tests;

public class BestTripTests
{
    private static TrailSummary Span(string start, string end) =>
        new(DateTime.Parse(start, System.Globalization.CultureInfo.InvariantCulture).ToUniversalTime(), DateTime.Parse(end, System.Globalization.CultureInfo.InvariantCulture).ToUniversalTime(), 1, TimeSpan.Zero, 2);

    private static readonly (int Id, DateOnly Start, DateOnly End)[] Trips =
    [
        (1, new DateOnly(2027, 3, 15), new DateOnly(2027, 3, 18)),
        (2, new DateOnly(2027, 3, 19), new DateOnly(2027, 3, 25)),
        (3, new DateOnly(2027, 7, 1), new DateOnly(2027, 7, 4)),
    ];

    [Fact]
    public void A_trail_inside_one_trip_suggests_that_trip()
    {
        Assert.Equal(3, TrailMath.BestTrip(Span("2027-07-02T14:00:00Z", "2027-07-02T20:00:00Z"), Trips));
    }

    [Fact]
    public void A_trail_across_two_trips_suggests_the_one_it_overlaps_most()
    {
        // From the evening of March 18 to the end of March 20: about a day in trip 1 (with the allowance) and two in trip 2.
        Assert.Equal(2, TrailMath.BestTrip(Span("2027-03-18T18:00:00Z", "2027-03-20T23:00:00Z"), Trips));
    }

    [Fact]
    public void A_tie_goes_to_the_trip_that_starts_first()
    {
        var same = new (int Id, DateOnly Start, DateOnly End)[] { (9, new DateOnly(2027, 3, 16), new DateOnly(2027, 3, 18)), (4, new DateOnly(2027, 3, 15), new DateOnly(2027, 3, 18)) };

        Assert.Equal(4, TrailMath.BestTrip(Span("2027-03-16T14:00:00Z", "2027-03-16T20:00:00Z"), same));
    }

    [Fact]
    public void A_trail_on_no_trip_suggests_none()
    {
        Assert.Null(TrailMath.BestTrip(Span("2027-05-01T14:00:00Z", "2027-05-01T20:00:00Z"), Trips));
    }
}

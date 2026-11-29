namespace Fibotrail.Trails.Tests;

public class HeatGridTests
{
    private static readonly DateTime Noon = new(2027, 3, 15, 16, 0, 0, DateTimeKind.Utc);

    /// <summary>Points every 5 seconds at one spot, with a jitter of about 1 m, for so many minutes.</summary>
    private static List<TrailPoint> Stay(DateTime start, double minutes, double latitude = 28.40021, double longitude = -81.55021) =>
        [.. Enumerable.Range(0, (int)(minutes * 12) + 1).Select(index => new TrailPoint(start.AddSeconds(index * 5), latitude + (index % 2 * 0.00001), longitude))];

    [Fact]
    public void An_hour_at_one_spot_is_an_hour_in_its_cell()
    {
        var cell = Assert.Single(HeatGrid.Cells([Stay(Noon, 60)], 28.4));

        Assert.Equal(60, cell.Minutes, 3);
        Assert.Equal(28.40021, cell.Latitude, 3);
    }

    [Fact]
    public void A_step_gives_its_time_to_the_cell_of_its_first_point()
    {
        // 10 minutes in one cell, then a single 5-second step into the next one north.
        var stay = Stay(Noon, 10);
        var moved = new TrailPoint(stay[^1].Time.AddSeconds(5), stay[^1].Latitude + 0.001, stay[^1].Longitude);

        var cells = HeatGrid.Cells([[.. stay, moved]], 28.4);

        Assert.Equal(10 + (5 / 60.0), Assert.Single(cells).Minutes, 3);
    }

    [Fact]
    public void A_gap_between_segments_adds_nothing()
    {
        var cells = HeatGrid.Cells([Stay(Noon, 10), Stay(Noon.AddMinutes(20), 10)], 28.4);

        Assert.Equal(20, Assert.Single(cells).Minutes, 3);
    }

    [Fact]
    public void The_hottest_cells_come_first_and_no_more_than_the_cap_are_returned()
    {
        // A walk north through 3,000 cells, a minute in each, then 2 hours at the end.
        var walk = Enumerable.Range(0, 3000).Select(index => new TrailPoint(Noon.AddMinutes(index), 28.40021 + (index * 0.00045), -81.55021)).ToList();
        var stay = Stay(walk[^1].Time.AddMinutes(1), 120, walk[^1].Latitude + 0.00045);

        var cells = HeatGrid.Cells([[.. walk, .. stay]], 28.4);

        Assert.Equal(HeatGrid.MaxCells, cells.Count);
        Assert.Equal(120, cells[0].Minutes, 0);
        Assert.True(cells.Zip(cells.Skip(1)).All(pair => pair.First.Minutes >= pair.Second.Minutes));
    }

    [Fact]
    public void Longest_stops_merge_touching_cells_and_keep_apart_ones_separate()
    {
        HeatCell Cell(int row, int column, double minutes) => new(row, column, row, column, minutes);

        var spots = HeatGrid.LongestStops([Cell(0, 0, 50), Cell(0, 1, 10), Cell(10, 10, 30), Cell(20, 20, 5), Cell(1, 1, 5), Cell(30, 30, 1)]);

        Assert.Equal([65, 30, 5], spots.Select(spot => spot.Minutes));
    }
}

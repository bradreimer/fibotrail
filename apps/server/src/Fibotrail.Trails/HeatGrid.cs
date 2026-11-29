namespace Fibotrail.Trails;

/// <summary>A square of the heat grid, about 50 m on a side, and the time spent in it.</summary>
/// <param name="Row">The cell's row, counted north from the equator.</param>
/// <param name="Column">The cell's column, counted east from the prime meridian.</param>
public sealed record HeatCell(int Row, int Column, double Latitude, double Longitude, double Minutes);

/// <summary>Neighboring cells among the hottest, merged into one place you stayed.</summary>
public sealed record LingerSpot(double Latitude, double Longitude, double Minutes);

/// <summary>
/// Where the time of a trail went: a grid of squares about 50 m on a side. Each step between two
/// consecutive points of a segment gives its time to the cell of its first point. A gap is never a
/// step, because segments are split there. Pure functions. See
/// docs/specs/gps-trails.md#where-you-lingered.
/// </summary>
public static class HeatGrid
{
    public const double CellMeters = 50;

    /// <summary>The most cells sent to the browser: the ones with the most time.</summary>
    public const int MaxCells = 2000;

    /// <summary>How many of the hottest cells make the Longest stops list.</summary>
    public const int SpotCells = 5;

    private const double MetersPerDegreeLatitude = 111_195;

    /// <summary>
    /// The cells with time in them, hottest first, at most <paramref name="maxCells"/>. The grid's
    /// columns are as wide as 50 m at <paramref name="referenceLatitude"/>, so every cell of a trip
    /// is about the same size on the ground.
    /// </summary>
    public static IReadOnlyList<HeatCell> Cells(IEnumerable<IReadOnlyList<TrailPoint>> segments, double referenceLatitude, int maxCells = MaxCells)
    {
        ArgumentNullException.ThrowIfNull(segments);
        var rowDegrees = CellMeters / MetersPerDegreeLatitude;
        var columnDegrees = CellMeters / (MetersPerDegreeLatitude * Math.Max(Math.Cos(double.DegreesToRadians(referenceLatitude)), 0.01));
        var seconds = new Dictionary<(int Row, int Column), double>();
        foreach (var segment in segments)
        {
            for (var index = 1; index < segment.Count; index++)
            {
                var first = segment[index - 1];
                var step = (segment[index].Time - first.Time).TotalSeconds;
                if (step <= 0)
                {
                    continue;
                }

                var cell = ((int)Math.Floor(first.Latitude / rowDegrees), (int)Math.Floor(first.Longitude / columnDegrees));
                seconds[cell] = seconds.GetValueOrDefault(cell) + step;
            }
        }

        return [.. seconds
            .OrderByDescending(pair => pair.Value)
            .ThenBy(pair => pair.Key.Row)
            .ThenBy(pair => pair.Key.Column)
            .Take(maxCells)
            .Select(pair => new HeatCell(pair.Key.Row, pair.Key.Column, (pair.Key.Row + 0.5) * rowDegrees, (pair.Key.Column + 0.5) * columnDegrees, pair.Value / 60))];
    }

    /// <summary>
    /// The places you stayed longest: the 5 hottest cells, with cells that touch, at a side or a
    /// corner, merged into one. Each spot's position is the time-weighted middle of its cells.
    /// Longest first.
    /// </summary>
    public static IReadOnlyList<LingerSpot> LongestStops(IReadOnlyList<HeatCell> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        var groups = new List<List<HeatCell>>();
        foreach (var cell in cells.OrderByDescending(cell => cell.Minutes).Take(SpotCells))
        {
            var touching = groups.Where(group => group.Any(other => Math.Abs(other.Row - cell.Row) <= 1 && Math.Abs(other.Column - cell.Column) <= 1)).ToList();
            var merged = new List<HeatCell> { cell };
            foreach (var group in touching)
            {
                merged.AddRange(group);
                groups.Remove(group);
            }

            groups.Add(merged);
        }

        return [.. groups
            .Select(group =>
            {
                var minutes = group.Sum(cell => cell.Minutes);
                return new LingerSpot(group.Sum(cell => cell.Latitude * cell.Minutes) / minutes, group.Sum(cell => cell.Longitude * cell.Minutes) / minutes, minutes);
            })
            .OrderByDescending(spot => spot.Minutes)];
    }
}

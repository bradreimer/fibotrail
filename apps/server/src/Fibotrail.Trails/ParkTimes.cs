namespace Fibotrail.Trails;

/// <summary>The time a trip's trails spent inside one park.</summary>
/// <param name="Days">The local days with time in the park, in date order.</param>
public sealed record ParkTime(string ParkId, TimeSpan Time, IReadOnlyList<DateOnly> Days);

/// <summary>
/// The time spent in each park, from the steps of a trail. A step between two consecutive points
/// of a segment counts toward a park when both points are in that park. A step across a gap is
/// never a step, because the segments are already split there, and a step that leaves or enters a
/// park doesn't count. Pure functions. See docs/specs/gps-trails.md#time-in-each-park.
/// </summary>
public static class ParkTimes
{
    /// <param name="parkAt">The ID of the park a position is in, or null.</param>
    public static IReadOnlyList<ParkTime> Measure(IEnumerable<OffsetTrail> trails, Func<double, double, string?> parkAt)
    {
        ArgumentNullException.ThrowIfNull(trails);
        ArgumentNullException.ThrowIfNull(parkAt);
        var byPark = new Dictionary<string, SortedDictionary<DateOnly, TimeSpan>>(StringComparer.Ordinal);
        foreach (var trail in trails)
        {
            foreach (var segment in trail.Segments)
            {
                string? previousPark = null;
                TrailPoint? previous = null;
                foreach (var point in segment)
                {
                    var park = parkAt(point.Latitude, point.Longitude);
                    if (previous is not null && park is not null && park == previousPark && point.Time > previous.Time)
                    {
                        AddStep(byPark, park, TrailDays.LocalTime(previous, trail.OffsetMinutes), TrailDays.LocalTime(point, trail.OffsetMinutes));
                    }

                    previous = point;
                    previousPark = park;
                }
            }
        }

        return [.. byPark
            .Select(pair => new ParkTime(pair.Key, new TimeSpan(pair.Value.Values.Sum(time => time.Ticks)), [.. pair.Value.Where(day => day.Value > TimeSpan.Zero).Select(day => day.Key)]))
            .OrderByDescending(time => time.Time)
            .ThenBy(time => time.ParkId, StringComparer.Ordinal)];
    }

    /// <summary>Adds a step to its local day, or to two days when it crosses local midnight.</summary>
    private static void AddStep(Dictionary<string, SortedDictionary<DateOnly, TimeSpan>> byPark, string park, DateTime from, DateTime to)
    {
        if (!byPark.TryGetValue(park, out var days))
        {
            days = [];
            byPark[park] = days;
        }

        while (DateOnly.FromDateTime(from) != DateOnly.FromDateTime(to))
        {
            var midnight = from.Date.AddDays(1);
            Add(days, DateOnly.FromDateTime(from), midnight - from);
            from = midnight;
        }

        Add(days, DateOnly.FromDateTime(from), to - from);
    }

    private static void Add(SortedDictionary<DateOnly, TimeSpan> days, DateOnly day, TimeSpan time) =>
        days[day] = days.GetValueOrDefault(day) + time;
}

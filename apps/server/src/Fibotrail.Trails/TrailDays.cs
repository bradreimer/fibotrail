namespace Fibotrail.Trails;

/// <summary>A trail to split into days, with its offset: local time = UTC time + offset.</summary>
public sealed record OffsetTrail(int TrailId, int OffsetMinutes, IReadOnlyList<IReadOnlyList<TrailPoint>> Segments);

/// <summary>A run of one trail's points that all fall on one local day. Times stay in UTC.</summary>
public sealed record DaySegment(int TrailId, int OffsetMinutes, IReadOnlyList<TrailPoint> Points);

/// <summary>
/// Splits a trip's trails into local days, for the day chips and playback. A day is the local date
/// of each point, using its trail's offset from photo alignment. Pure functions. See
/// docs/specs/gps-trails.md#days-and-playback.
/// </summary>
public static class TrailDays
{
    /// <summary>The local time of a point on a trail with this offset.</summary>
    public static DateTime LocalTime(TrailPoint point, int offsetMinutes)
    {
        ArgumentNullException.ThrowIfNull(point);
        return DateTime.SpecifyKind(point.Time.AddMinutes(offsetMinutes), DateTimeKind.Unspecified);
    }

    /// <summary>
    /// Each local day with trail points, in date order, with that day's segments in time order. A
    /// segment that crosses local midnight is cut there, so each piece belongs to one day.
    /// </summary>
    public static IReadOnlyList<(DateOnly Date, IReadOnlyList<DaySegment> Segments)> Split(IEnumerable<OffsetTrail> trails)
    {
        ArgumentNullException.ThrowIfNull(trails);
        var days = new SortedDictionary<DateOnly, List<DaySegment>>();
        foreach (var trail in trails)
        {
            foreach (var segment in trail.Segments)
            {
                var run = new List<TrailPoint>();
                DateOnly? day = null;
                foreach (var point in segment)
                {
                    var date = DateOnly.FromDateTime(LocalTime(point, trail.OffsetMinutes));
                    if (day is { } current && current != date)
                    {
                        Add(days, current, new DaySegment(trail.TrailId, trail.OffsetMinutes, run));
                        run = [];
                    }

                    day = date;
                    run.Add(point);
                }

                if (day is { } last && run.Count > 0)
                {
                    Add(days, last, new DaySegment(trail.TrailId, trail.OffsetMinutes, run));
                }
            }
        }

        return [.. days.Select(pair => (pair.Key, (IReadOnlyList<DaySegment>)[.. pair.Value.OrderBy(segment => segment.Points[0].Time)]))];
    }

    private static void Add(SortedDictionary<DateOnly, List<DaySegment>> days, DateOnly date, DaySegment segment)
    {
        if (!days.TryGetValue(date, out var list))
        {
            list = [];
            days[date] = list;
        }

        list.Add(segment);
    }
}

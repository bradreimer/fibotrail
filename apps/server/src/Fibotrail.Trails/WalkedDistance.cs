using Fibotrail.Detection;

namespace Fibotrail.Trails;

/// <summary>
/// The distance walked on each local day, from a trip's trails. A step between two consecutive
/// points of a segment is walking when its speed is above 1 km/h, like moving time, and at most
/// 7 km/h. A faster step is a ride, a car, or a train. A gap is never a step, because segments are
/// split there. Pure functions. See docs/specs/gps-trails.md#distance-walked.
/// </summary>
public static class WalkedDistance
{
    /// <summary>The fastest step that still counts as walking. A first guess: see the spec's open questions.</summary>
    public const double MaxWalkingKmPerHour = 7;

    /// <summary>
    /// Kilometers walked on each local day with trail points, in date order. When two trails have
    /// points at the same time on one day, as two devices would, only the one with more points
    /// that day counts, so the walking isn't counted twice.
    /// </summary>
    public static IReadOnlyList<(DateOnly Date, double Km)> ByDay(IEnumerable<OffsetTrail> trails)
    {
        ArgumentNullException.ThrowIfNull(trails);
        var perTrail = new Dictionary<(DateOnly Day, int TrailId), DayOfTrail>();
        foreach (var trail in trails)
        {
            foreach (var segment in trail.Segments)
            {
                for (var index = 0; index < segment.Count; index++)
                {
                    var point = segment[index];
                    var local = TrailDays.LocalTime(point, trail.OffsetMinutes);
                    Of(perTrail, DateOnly.FromDateTime(local), trail.TrailId).Add(local);
                    if (index == 0)
                    {
                        continue;
                    }

                    var previous = segment[index - 1];
                    var hours = (point.Time - previous.Time).TotalHours;
                    var km = Geo.DistanceKm(new GeoPoint(previous.Latitude, previous.Longitude), new GeoPoint(point.Latitude, point.Longitude));
                    if (hours <= 0 || km / hours <= TrailMath.MovingKmPerHour || km / hours > MaxWalkingKmPerHour)
                    {
                        continue;
                    }

                    // A step across local midnight is shared between the two days by time.
                    var from = TrailDays.LocalTime(previous, trail.OffsetMinutes);
                    while (DateOnly.FromDateTime(from) != DateOnly.FromDateTime(local))
                    {
                        var midnight = from.Date.AddDays(1);
                        Of(perTrail, DateOnly.FromDateTime(from), trail.TrailId).Km += km * (midnight - from).TotalHours / hours;
                        from = midnight;
                    }

                    Of(perTrail, DateOnly.FromDateTime(local), trail.TrailId).Km += km * (local - from).TotalHours / hours;
                }
            }
        }

        return [.. perTrail.GroupBy(pair => pair.Key.Day)
            .OrderBy(group => group.Key)
            .Select(group => (group.Key, Counted(group.Select(pair => pair.Value)).Sum(day => day.Km)))];
    }

    /// <summary>
    /// The trails of one day that count: those whose times that day overlap form a group, and the
    /// one with the most points in each group counts.
    /// </summary>
    private static IEnumerable<DayOfTrail> Counted(IEnumerable<DayOfTrail> days)
    {
        var group = new List<DayOfTrail>();
        var groupEnd = DateTime.MinValue;
        foreach (var day in days.OrderBy(day => day.First))
        {
            if (group.Count > 0 && day.First > groupEnd)
            {
                yield return group.MaxBy(item => item.Points)!;
                group = [];
            }

            group.Add(day);
            groupEnd = day.Last > groupEnd ? day.Last : groupEnd;
        }

        if (group.Count > 0)
        {
            yield return group.MaxBy(item => item.Points)!;
        }
    }

    private static DayOfTrail Of(Dictionary<(DateOnly, int), DayOfTrail> days, DateOnly day, int trailId)
    {
        if (!days.TryGetValue((day, trailId), out var found))
        {
            found = new DayOfTrail();
            days[(day, trailId)] = found;
        }

        return found;
    }

    private sealed class DayOfTrail
    {
        public double Km { get; set; }

        public int Points { get; private set; }

        public DateTime First { get; private set; } = DateTime.MaxValue;

        public DateTime Last { get; private set; } = DateTime.MinValue;

        public void Add(DateTime local)
        {
            Points++;
            First = local < First ? local : First;
            Last = local > Last ? local : Last;
        }
    }
}

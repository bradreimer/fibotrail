using static Fibotrail.Detection.Tests.Synthetic;

namespace Fibotrail.Detection.Tests;

/// <summary>Tests that measure time. They run alone, so no other test in the process adds to the time they measure.</summary>
[CollectionDefinition(nameof(DetectionSpeed), DisableParallelization = true)]
public sealed class DetectionSpeed;

[Collection(nameof(DetectionSpeed))]
public class DetectionSpeedTests
{
    [Fact]
    public void Seventy_thousand_photos_are_detected_in_a_few_seconds()
    {
        // The size of the maintainer's library: 85 percent of photos have no position.
        var photos = new List<PhotoPoint>();
        for (var year = 2012; year < 2027; year++)
        {
            photos.AddRange(At(null, 4000, Time(year, 1, 1), Time(year, 12, 31)));
            // Home photos stop while you're away. A photo at home would end the trip.
            photos.AddRange(At(Home, 100, Time(year, 1, 1), Time(year, 3, 9)));
            photos.AddRange(At(Home, 200, Time(year, 3, 21), Time(year, 7, 2)));
            photos.AddRange(At(Home, 200, Time(year, 7, 7), Time(year, 12, 30)));
            photos.AddRange(At(Park, 150, Time(year, 3, 10, 9), Time(year, 3, 20, 18), "Parkville"));
            photos.AddRange(At(Lake, 80, Time(year, 7, 3, 9), Time(year, 7, 6, 18), "Lakeside"));
        }

        // CPU time, not the clock: CI runs every test project at once, and on a busy runner the
        // clock more than doubles while the work stays the same. This collection runs alone in
        // its process, so the process's CPU time is this detection's.
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        process.Refresh();
        var before = process.TotalProcessorTime;
        var trips = TripDetector.Detect(photos, Home);
        process.Refresh();
        var cpu = process.TotalProcessorTime - before;

        Assert.Equal(30, trips.Count);
        Assert.True(photos.Count > 70000);
        Assert.True(cpu < TimeSpan.FromSeconds(10), $"Detection used {cpu.TotalSeconds:0.0} seconds of CPU time.");
    }
}

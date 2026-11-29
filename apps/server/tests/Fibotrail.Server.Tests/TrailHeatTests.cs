using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Fibotrail.Server.Tests;

/// <summary>Where a trip's trail lingered. See docs/specs/gps-trails.md#where-you-lingered.</summary>
public class TrailHeatTests
{
    private static readonly DateTime March15 = new(2027, 3, 15, 9, 0, 0);
    private static readonly DateTime StartUtc = new(2027, 3, 15, 14, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// An hour at a café beside the Orlando stop, a point every 5 seconds, then 10 minutes walking
    /// north at 5 km/h, then 10 minutes with no points, then 20 minutes at a bench.
    /// </summary>
    private static (IEnumerable<(DateTime, double, double)> First, IEnumerable<(DateTime, double, double)> AfterGap) Day()
    {
        var cafe = Enumerable.Range(0, 721).Select(index => (StartUtc.AddSeconds(index * 5), 28.40021 + (index % 2 * 0.00001), -81.55021));
        var walk = Enumerable.Range(1, 120).Select(index => (StartUtc.AddHours(1).AddSeconds(index * 5), 28.40021 + (index * 0.0000625), -81.55021));
        var bench = Enumerable.Range(0, 241).Select(index => (StartUtc.AddMinutes(80).AddSeconds(index * 5), 28.40771, -81.55021));
        return ([.. cafe, .. walk], bench);
    }

    private static string Gpx(params IEnumerable<(DateTime Time, double Latitude, double Longitude)>[] segments)
    {
        var text = new StringBuilder("<gpx version=\"1.1\" xmlns=\"http://www.topografix.com/GPX/1/1\"><trk>");
        foreach (var segment in segments)
        {
            text.Append("<trkseg>");
            foreach (var (time, latitude, longitude) in segment)
            {
                text.Append(CultureInfo.InvariantCulture, $"<trkpt lat=\"{latitude:R}\" lon=\"{longitude:R}\"><time>{time:yyyy-MM-dd'T'HH:mm:ss'Z'}</time></trkpt>");
            }

            text.Append("</trkseg>");
        }

        return text.Append("</trk></gpx>").ToString();
    }

    private static async Task<(TestApp App, Browser Browser, int Id)> StartAsync()
    {
        var app = await TestApp.StartAsync();
        app.Immich.Assets.AddRange(TripLibrary.AtHome());
        app.Immich.Assets.AddRange(TripLibrary.Trip(March15, 4, 40));
        var browser = await TripLibrary.ScanAndConfirmHomeAsync(app);
        var id = await app.WithDbAsync(db => db.Trips.Select(trip => trip.Id).SingleAsync());
        return (app, browser, id);
    }

    private static async Task AddTrailAsync(Browser browser, int tripId, string gpx)
    {
        var token = (await browser.GetJsonAsync("/api/session")).GetProperty("csrfToken").GetString()!;
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/trips/{tripId}/trails?name=day.gpx")
        {
            Content = new ByteArrayContent(Encoding.UTF8.GetBytes(gpx)),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/gpx+xml");
        request.Headers.Add("X-CSRF-Token", token);
        Assert.Equal(HttpStatusCode.OK, (await browser.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task An_hour_at_one_spot_is_the_hottest_cell_and_the_first_longest_stop_named_after_the_nearest_stop()
    {
        var (app, browser, id) = await StartAsync();
        await using var _ = app;
        var (first, afterGap) = Day();
        await AddTrailAsync(browser, id, Gpx(first, afterGap));

        var heat = await browser.GetJsonAsync($"/api/trips/{id}/trails/heat");

        var cells = heat.GetProperty("cells").EnumerateArray().ToList();
        Assert.Equal(60, cells[0].GetProperty("minutes").GetDouble(), 0);
        Assert.Equal(28.4002, cells[0].GetProperty("latitude").GetDouble(), 3);
        var stops = heat.GetProperty("longestStops").EnumerateArray().ToList();
        Assert.Equal(60, stops[0].GetProperty("minutes").GetInt32());
        Assert.Equal("Orlando", stops[0].GetProperty("place").GetString());

        // The bench, 830 m north, is the second stop. The 10 minutes with no points add nothing anywhere.
        Assert.Equal(20, stops[1].GetProperty("minutes").GetInt32());
        Assert.Equal(60 + 10 + 20, cells.Sum(cell => cell.GetProperty("minutes").GetDouble()), 0);
    }

    [Fact]
    public async Task A_spot_far_from_every_stop_is_unnamed()
    {
        var (app, browser, id) = await StartAsync();
        await using var _ = app;
        await AddTrailAsync(browser, id, Gpx(Enumerable.Range(0, 100).Select(index => (StartUtc.AddSeconds(index * 5), 28.5, -81.55))));

        var stop = (await browser.GetJsonAsync($"/api/trips/{id}/trails/heat")).GetProperty("longestStops").EnumerateArray().Single();

        Assert.Equal(JsonValueKind.Null, stop.GetProperty("place").ValueKind);
    }

    [Fact]
    public async Task A_trip_with_no_trail_has_no_heat_and_an_unknown_trip_is_not_found()
    {
        var (app, browser, id) = await StartAsync();
        await using var _ = app;

        var heat = await browser.GetJsonAsync($"/api/trips/{id}/trails/heat");

        Assert.Empty(heat.GetProperty("cells").EnumerateArray());
        Assert.Empty(heat.GetProperty("longestStops").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync("/api/trips/9999/trails/heat", asPage: false)).StatusCode);
    }
}

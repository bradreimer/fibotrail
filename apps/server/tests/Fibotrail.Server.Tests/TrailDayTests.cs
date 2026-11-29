using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Fibotrail.Server.Trails;
using Microsoft.EntityFrameworkCore;

namespace Fibotrail.Server.Tests;

/// <summary>The days of a trip's trails, and one day's line for playback. See docs/specs/gps-trails.md#days-and-playback.</summary>
public class TrailDayTests
{
    private static readonly DateTime March15 = new(2027, 3, 15, 9, 0, 0);

    /// <summary>Orlando in March: photo local time = trail UTC time − 4 hours.</summary>
    private const int Offset = -240;

    /// <summary>A 4-hour walk from 14:00 UTC, 10:00 local, on a day: a point every 5 seconds, zigzagging so it doesn't simplify away.</summary>
    private static IEnumerable<(DateTime Time, double Latitude, double Longitude)> Walk(DateTime day, int points = 2880, int seconds = 5) =>
        Enumerable.Range(0, points).Select(index => (
            day.Date.AddHours(14).AddSeconds(index * seconds),
            28.4 + (index * 0.00005),
            -81.55 + (index % 2 == 0 ? 0 : 0.0002)));

    private static string Gpx(IEnumerable<IEnumerable<(DateTime Time, double Latitude, double Longitude)>> segments)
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

    /// <summary>Adds a trail and sets its offset, so the days don't depend on the estimate.</summary>
    private static async Task AddTrailAsync(Browser browser, int tripId, string gpx)
    {
        var token = (await browser.GetJsonAsync("/api/session")).GetProperty("csrfToken").GetString()!;
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/trips/{tripId}/trails?name=walk.gpx")
        {
            Content = new ByteArrayContent(Encoding.UTF8.GetBytes(gpx)),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/gpx+xml");
        request.Headers.Add("X-CSRF-Token", token);
        var response = await browser.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var trailId = document.RootElement.GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.NoContent, (await browser.SendJsonAsync(HttpMethod.Put, $"/api/trips/{tripId}/trails/{trailId}/offset", new OffsetChange(Offset))).StatusCode);
    }

    [Fact]
    public async Task A_trail_on_4_days_has_4_days_numbered_from_the_trips_first_day()
    {
        var (app, browser, id) = await StartAsync();
        await using var _ = app;
        await AddTrailAsync(browser, id, Gpx([Walk(March15), Walk(March15.AddDays(1)), Walk(March15.AddDays(3))]));

        var days = (await browser.GetJsonAsync($"/api/trips/{id}/trails/days")).EnumerateArray().ToList();

        // March 17 has no trail points, so it has no day.
        Assert.Equal(["2027-03-15", "2027-03-16", "2027-03-18"], days.Select(day => day.GetProperty("date").GetString()));
        Assert.Equal([1, 2, 4], days.Select(day => day.GetProperty("dayNumber").GetInt32()));
        Assert.All(days, day => Assert.Equal(2880, day.GetProperty("pointCount").GetInt32()));
    }

    [Fact]
    public async Task A_day_has_only_its_own_points_with_local_times_and_its_photos()
    {
        var (app, browser, id) = await StartAsync();
        await using var _ = app;
        await AddTrailAsync(browser, id, Gpx([Walk(March15), Walk(March15.AddDays(1))]));

        var day = await browser.GetJsonAsync($"/api/trips/{id}/trails/days/2027-03-16");

        Assert.Equal(2, day.GetProperty("dayNumber").GetInt32());
        var points = day.GetProperty("segments").EnumerateArray().SelectMany(segment => segment.EnumerateArray()).ToList();
        Assert.NotEmpty(points);
        Assert.Equal(new DateTime(2027, 3, 16, 10, 0, 0), points[0].GetProperty("localTime").GetDateTime());
        Assert.All(points, point => Assert.Equal(new DateOnly(2027, 3, 16), DateOnly.FromDateTime(point.GetProperty("localTime").GetDateTime())));
        var photos = day.GetProperty("photos").EnumerateArray().ToList();
        Assert.NotEmpty(photos);
        Assert.All(photos, photo => Assert.Equal(new DateOnly(2027, 3, 16), DateOnly.FromDateTime(photo.GetProperty("localTime").GetDateTime())));
    }

    [Fact]
    public async Task A_day_sends_no_more_than_5000_points()
    {
        var (app, browser, id) = await StartAsync();
        await using var _ = app;
        await AddTrailAsync(browser, id, Gpx([Walk(March15, points: 30000, seconds: 1)]));

        var day = await browser.GetJsonAsync($"/api/trips/{id}/trails/days/2027-03-15");

        Assert.Equal(30000, (await browser.GetJsonAsync($"/api/trips/{id}/trails/days")).EnumerateArray().Single().GetProperty("pointCount").GetInt32());
        Assert.InRange(day.GetProperty("segments").EnumerateArray().Sum(segment => segment.GetArrayLength()), 2, TrailStore.MaxDayPoints);
    }

    [Fact]
    public async Task An_unknown_date_or_trip_is_not_found()
    {
        var (app, browser, id) = await StartAsync();
        await using var _ = app;
        await AddTrailAsync(browser, id, Gpx([Walk(March15)]));

        Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync($"/api/trips/{id}/trails/days/2027-03-17", asPage: false)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync("/api/trips/9999/trails/days", asPage: false)).StatusCode);
        Assert.DoesNotContain((await browser.GetJsonAsync($"/api/trips/{id}/trails/days")).EnumerateArray(), day => day.GetProperty("date").GetString() == "2027-03-17");
    }

    [Fact]
    public async Task A_trip_with_no_trail_has_no_days()
    {
        var (app, browser, id) = await StartAsync();
        await using var _ = app;

        Assert.Empty((await browser.GetJsonAsync($"/api/trips/{id}/trails/days")).EnumerateArray());
    }
}

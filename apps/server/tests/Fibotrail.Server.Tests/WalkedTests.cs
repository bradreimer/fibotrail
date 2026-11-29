using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Fibotrail.Server.Trails;
using Microsoft.EntityFrameworkCore;

namespace Fibotrail.Server.Tests;

/// <summary>The distance walked each day, from a trip's GPS trail. See docs/specs/gps-trails.md#distance-walked.</summary>
public class WalkedTests
{
    private static readonly DateTime March15 = new(2027, 3, 15, 9, 0, 0);

    /// <summary>14:00 UTC on the trip's first day, 10:00 in Orlando.</summary>
    private static readonly DateTime StartUtc = new(2027, 3, 15, 14, 0, 0, DateTimeKind.Utc);

    /// <summary>An hour's walk north at 5 km/h, then 20 minutes' drive at 60 km/h: a point every 5 seconds.</summary>
    private static IEnumerable<(DateTime Time, double Latitude, double Longitude)> WalkThenDrive()
    {
        var latitude = 28.4;
        var time = StartUtc;
        for (var index = 0; index <= 720; index++)
        {
            yield return (time, latitude, -81.55);
            time = time.AddSeconds(5);
            latitude += 5.0 * 5 / 3600 / 111.195;
        }

        for (var index = 0; index < 240; index++)
        {
            yield return (time, latitude, -81.55);
            time = time.AddSeconds(5);
            latitude += 60.0 * 5 / 3600 / 111.195;
        }
    }

    private static string Gpx(IEnumerable<(DateTime Time, double Latitude, double Longitude)> points)
    {
        var text = new StringBuilder("<gpx version=\"1.1\" xmlns=\"http://www.topografix.com/GPX/1/1\"><trk><trkseg>");
        foreach (var (time, latitude, longitude) in points)
        {
            text.Append(CultureInfo.InvariantCulture, $"<trkpt lat=\"{latitude:R}\" lon=\"{longitude:R}\"><time>{time:yyyy-MM-dd'T'HH:mm:ss'Z'}</time></trkpt>");
        }

        return text.Append("</trkseg></trk></gpx>").ToString();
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
        Assert.Equal(HttpStatusCode.NoContent, (await browser.SendJsonAsync(HttpMethod.Put, $"/api/trips/{tripId}/trails/{trailId}/offset", new OffsetChange(-240))).StatusCode);
    }

    [Fact]
    public async Task A_day_with_a_walk_and_a_drive_counts_only_the_walk_and_the_trip_adds_up_its_days()
    {
        var (app, browser, id) = await StartAsync();
        await using var _ = app;
        var before = await browser.GetJsonAsync($"/api/trips/{id}");
        Assert.Equal(JsonValueKind.Null, before.GetProperty("stats").GetProperty("walkedKm").ValueKind);
        Assert.All(before.GetProperty("days").EnumerateArray(), day => Assert.Equal(JsonValueKind.Null, day.GetProperty("walkedKm").ValueKind));

        await AddTrailAsync(browser, id, Gpx(WalkThenDrive()));

        var after = await browser.GetJsonAsync($"/api/trips/{id}");
        var days = after.GetProperty("days").EnumerateArray().ToList();
        Assert.Equal(5.0, days[0].GetProperty("walkedKm").GetDouble(), 1);
        Assert.All(days.Skip(1), day => Assert.Equal(JsonValueKind.Null, day.GetProperty("walkedKm").ValueKind));
        Assert.Equal(5.0, after.GetProperty("stats").GetProperty("walkedKm").GetDouble(), 1);

        // The photo route's distance doesn't change.
        Assert.Equal(before.GetProperty("stats").GetProperty("distanceKm").GetDouble(), after.GetProperty("stats").GetProperty("distanceKm").GetDouble());
    }
}

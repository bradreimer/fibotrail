using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Fibotrail.Server.Collections;
using Fibotrail.Server.Trails;
using Microsoft.EntityFrameworkCore;

namespace Fibotrail.Server.Tests;

/// <summary>Time in each park from a GPS trail, with the real Magic Kingdom boundary. See docs/specs/gps-trails.md#time-in-each-park.</summary>
public class ParkTimeTests
{
    private static readonly DateTime March15 = new(2027, 3, 15, 9, 0, 0);

    /// <summary>The trail starts at 14:00 UTC, 10:00 in Orlando.</summary>
    private static readonly DateTime StartUtc = new(2027, 3, 15, 14, 0, 0, DateTimeKind.Utc);

    /// <summary>Inside the Magic Kingdom, 165 m north of its southern edge.</summary>
    private const double InsideLatitude = 28.4165;

    /// <summary>890 m further south: outside the park, but less than the 1 km that starts a gap.</summary>
    private const double OutsideLatitude = 28.4085;

    private const double Longitude = -81.581;

    /// <summary>The collection files of the repository, with the real park boundaries.</summary>
    private static CollectionCatalog RealCatalog()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "collections", "disney-parks.yaml")))
        {
            directory = directory.Parent;
        }

        return CollectionFiles.Load(Path.Combine(directory!.FullName, "collections"));
    }

    /// <summary>3 hours inside the park, a point every 5 seconds, then 1 hour walking south outside it.</summary>
    private static IEnumerable<(DateTime Time, double Latitude, double Longitude)> ThreeHoursIn()
    {
        var inside = 3 * 720;
        for (var index = 0; index <= inside; index++)
        {
            yield return (StartUtc.AddSeconds(index * 5), InsideLatitude + (index % 2 * 0.00002), Longitude);
        }

        for (var index = 1; index <= 720; index++)
        {
            yield return (StartUtc.AddSeconds((inside + index) * 5), OutsideLatitude - (index * 0.00006), Longitude);
        }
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

    /// <summary>A trip whose photos are in the Magic Kingdom, so the trip page lists it from photos.</summary>
    private static async Task<(TestApp App, Browser Browser, int Id)> StartAsync()
    {
        var app = await TestApp.StartAsync(collections: RealCatalog());
        app.Immich.Assets.AddRange(TripLibrary.AtHome());
        app.Immich.Assets.AddRange(TripLibrary.Trip(March15, 2, 20, 28.419, -81.581, "Bay Lake", "Florida"));
        var browser = await TripLibrary.ScanAndConfirmHomeAsync(app);
        var id = await app.WithDbAsync(db => db.Trips.Select(trip => trip.Id).SingleAsync());
        Assert.Equal(HttpStatusCode.NoContent, (await browser.SendJsonAsync(HttpMethod.Post, $"/api/trips/{id}/decision", new { action = "add" })).StatusCode);
        return (app, browser, id);
    }

    private static async Task AddTrailAsync(Browser browser, int tripId, string gpx)
    {
        var token = (await browser.GetJsonAsync("/api/session")).GetProperty("csrfToken").GetString()!;
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/trips/{tripId}/trails?name=park.gpx")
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

    private static async Task<JsonElement> MagicKingdomAsync(Browser browser, int id) =>
        (await browser.GetJsonAsync($"/api/trips/{id}")).GetProperty("parks").EnumerateArray().Single(park => park.GetProperty("name").GetString() == "Magic Kingdom");

    [Fact]
    public async Task Three_hours_inside_the_Magic_Kingdom_and_one_outside_count_3_hours()
    {
        var (app, browser, id) = await StartAsync();
        await using var _ = app;
        var before = await browser.GetJsonAsync("/api/collections/disney-parks");
        Assert.Equal(JsonValueKind.Null, (await MagicKingdomAsync(browser, id)).GetProperty("trailMinutes").ValueKind);

        await AddTrailAsync(browser, id, Gpx(ThreeHoursIn()));

        var park = await MagicKingdomAsync(browser, id);
        Assert.InRange(park.GetProperty("trailMinutes").GetInt32(), 179, 181);
        Assert.Equal(1, park.GetProperty("trailDays").GetInt32());
        Assert.Equal("photos", park.GetProperty("source").GetString());

        // Park days still come from photos, so the collection doesn't change.
        Assert.Equal(before.GetRawText(), (await browser.GetJsonAsync("/api/collections/disney-parks")).GetRawText());
    }

    [Fact]
    public async Task A_10_minute_gap_inside_the_park_doesnt_count()
    {
        var (app, browser, id) = await StartAsync();
        await using var _ = app;
        var morning = Enumerable.Range(0, 721).Select(index => (StartUtc.AddSeconds(index * 5), InsideLatitude, Longitude));
        var afterGap = Enumerable.Range(0, 721).Select(index => (StartUtc.AddMinutes(70).AddSeconds(index * 5), InsideLatitude, Longitude));

        await AddTrailAsync(browser, id, Gpx([.. morning, .. afterGap]));

        Assert.InRange((await MagicKingdomAsync(browser, id)).GetProperty("trailMinutes").GetInt32(), 119, 121);
    }

    [Fact]
    public async Task A_trail_that_never_enters_a_visited_park_leaves_its_line_without_time()
    {
        var (app, browser, id) = await StartAsync();
        await using var _ = app;

        await AddTrailAsync(browser, id, Gpx(Enumerable.Range(0, 100).Select(index => (StartUtc.AddSeconds(index * 5), 28.30, -81.40))));

        var park = await MagicKingdomAsync(browser, id);
        Assert.Equal(JsonValueKind.Null, park.GetProperty("trailMinutes").ValueKind);
        Assert.Equal(JsonValueKind.Null, park.GetProperty("trailDays").ValueKind);
    }
}

using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Fibotrail.Server.Data;
using Fibotrail.Server.Trails;
using Fibotrail.Server.Trips;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Fibotrail.Server.Tests;

public class TrailImportTests
{
    private static readonly DateTime March15 = new(2027, 3, 15, 9, 0, 0);
    private static readonly DateTime July2 = new(2027, 7, 2, 9, 0, 0);

    /// <summary>A walk in Orlando at 14:00 UTC on a day: 50 points, 5 seconds and 7 m apart.</summary>
    private static string Gpx(DateTime dayUtc, string note = "")
    {
        var text = new StringBuilder($"<?xml version=\"1.0\"?>\n<gpx version=\"1.1\" xmlns=\"http://www.topografix.com/GPX/1/1\">{note}<trk><trkseg>");
        for (var index = 0; index < 50; index++)
        {
            var time = dayUtc.Date.AddHours(14).AddSeconds(index * 5);
            text.Append(CultureInfo.InvariantCulture, $"<trkpt lat=\"{28.4 + (index * 0.007 / 111.195):R}\" lon=\"-81.55\"><time>{time:yyyy-MM-dd'T'HH:mm:ss'Z'}</time></trkpt>");
        }

        return text.Append("</trkseg></trk></gpx>").ToString();
    }

    /// <summary>A server with a watched folder, and two added trips: Orlando in March and Orlando in July.</summary>
    private static async Task<(TestApp App, Browser Browser, string Folder, int March, int July)> StartAsync()
    {
        // Inside the data folder, so it's deleted with the test app.
        var data = Directory.CreateTempSubdirectory("fibotrail-test-").FullName;
        var import = Directory.CreateDirectory(Path.Combine(data, "import")).FullName;
        var app = await TestApp.StartAsync(data, trailImport: import);
        app.Immich.Assets.AddRange(TripLibrary.AtHome());
        app.Immich.Assets.AddRange(TripLibrary.Trip(March15, 4, 40));
        app.Immich.Assets.AddRange(TripLibrary.Trip(July2, 3, 30));
        var browser = await TripLibrary.ScanAndConfirmHomeAsync(app);
        var trips = await app.WithDbAsync(db => db.Trips.OrderBy(trip => trip.StartDate).Select(trip => trip.Id).ToListAsync());
        foreach (var trip in trips)
        {
            Assert.Equal(HttpStatusCode.NoContent, (await browser.SendJsonAsync(HttpMethod.Post, $"/api/trips/{trip}/decision", new DecisionRequest(DecisionAction.Add))).StatusCode);
        }

        return (app, browser, import, trips[0], trips[1]);
    }

    private static Task<int> ScanAsync(TestApp app) =>
        app.App.Services.GetRequiredService<TrailImportScanner>().ScanAsync(CancellationToken.None);

    private static async Task<List<JsonElement>> WaitingAsync(Browser browser) =>
        [.. (await browser.GetJsonAsync("/api/trail-imports")).GetProperty("waiting").EnumerateArray()];

    [Fact]
    public async Task With_no_watched_folder_the_feature_is_off_and_logs_nothing()
    {
        var logs = new CollectingLoggerProvider();
        await using var app = await TestApp.StartAsync(logging: logs);
        var browser = await app.SignedInBrowserAsync();

        var list = await browser.GetJsonAsync("/api/trail-imports");

        Assert.False(list.GetProperty("enabled").GetBoolean());
        Assert.Equal(0, list.GetProperty("waiting").GetArrayLength());
        Assert.Equal(0, await ScanAsync(app));
        Assert.DoesNotContain(logs.Lines, line => line.Contains("watched folder", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task A_new_file_is_listed_with_its_summary_and_the_trip_it_overlaps()
    {
        var (app, browser, folder, march, _) = await StartAsync();
        await using var _ = app;
        await File.WriteAllTextAsync(Path.Combine(folder, "2027-03-16.gpx"), Gpx(March15.AddDays(1)));

        Assert.Equal(1, await ScanAsync(app));

        var item = Assert.Single(await WaitingAsync(browser));
        Assert.Equal("2027-03-16.gpx", item.GetProperty("fileName").GetString());
        Assert.Equal(50, item.GetProperty("pointCount").GetInt32());
        Assert.Equal(0.34, item.GetProperty("distanceKm").GetDouble(), 2);
        Assert.Equal(march, item.GetProperty("suggestedTrip").GetProperty("id").GetInt32());
        Assert.Equal(JsonValueKind.Null, item.GetProperty("problem").ValueKind);
    }

    [Fact]
    public async Task Add_to_trip_adds_the_trail_and_leaves_the_file_in_the_folder_as_it_was()
    {
        var (app, browser, folder, march, _) = await StartAsync();
        await using var _ = app;
        var path = Path.Combine(folder, "day.gpx");
        await File.WriteAllTextAsync(path, Gpx(March15));
        var original = await File.ReadAllBytesAsync(path);
        await ScanAsync(app);
        var id = (await WaitingAsync(browser))[0].GetProperty("id").GetInt32();

        var response = await browser.SendJsonAsync(HttpMethod.Post, $"/api/trail-imports/{id}/add", new TrailImportAdd(march));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var trail = Assert.Single((await browser.GetJsonAsync($"/api/trips/{march}/trails")).EnumerateArray());
        Assert.Equal("day.gpx", trail.GetProperty("originalName").GetString());
        Assert.Equal(original, await File.ReadAllBytesAsync(path));
        var kept = await app.WithDbAsync(db => db.Trails.AsNoTracking().SingleAsync());
        Assert.Equal(original, await File.ReadAllBytesAsync(Path.Combine(app.Settings.TrailDirectory, kept.FileName)));
        Assert.Empty(await WaitingAsync(browser));
        Assert.Equal(0, await ScanAsync(app));
    }

    [Fact]
    public async Task A_file_can_be_added_to_a_trip_it_doesnt_overlap()
    {
        var (app, browser, folder, _, july) = await StartAsync();
        await using var _ = app;
        await File.WriteAllTextAsync(Path.Combine(folder, "march.gpx"), Gpx(March15));
        await ScanAsync(app);
        var id = (await WaitingAsync(browser))[0].GetProperty("id").GetInt32();

        var response = await browser.SendJsonAsync(HttpMethod.Post, $"/api/trail-imports/{id}/add", new TrailImportAdd(july));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Single((await browser.GetJsonAsync($"/api/trips/{july}/trails")).EnumerateArray());
    }

    [Fact]
    public async Task An_ignored_file_isnt_offered_again_after_a_rename_and_a_restart()
    {
        var (app, browser, folder, _, _) = await StartAsync();
        var data = app.Settings.DataDirectory;
        var immich = app.Immich;
        await File.WriteAllTextAsync(Path.Combine(folder, "old.gpx"), Gpx(March15));
        await ScanAsync(app);
        var id = (await WaitingAsync(browser))[0].GetProperty("id").GetInt32();

        Assert.Equal(HttpStatusCode.NoContent, (await browser.SendJsonAsync(HttpMethod.Post, $"/api/trail-imports/{id}/ignore")).StatusCode);
        File.Move(Path.Combine(folder, "old.gpx"), Path.Combine(folder, "renamed.GPX"));
        await app.StopAsync();

        await using var restarted = await TestApp.StartAsync(data, immich, trailImport: folder);
        var again = await restarted.SignedInBrowserAsync();
        Assert.Equal(0, await ScanAsync(restarted));
        Assert.Empty(await WaitingAsync(again));
    }

    [Fact]
    public async Task The_same_file_in_two_subfolders_is_offered_once()
    {
        var (app, browser, folder, _, _) = await StartAsync();
        await using var _ = app;
        Directory.CreateDirectory(Path.Combine(folder, "logger", "card"));
        Directory.CreateDirectory(Path.Combine(folder, "copy"));
        await File.WriteAllTextAsync(Path.Combine(folder, "logger", "card", "day.gpx"), Gpx(March15));
        await File.WriteAllTextAsync(Path.Combine(folder, "copy", "day.gpx"), Gpx(March15));
        await File.WriteAllTextAsync(Path.Combine(folder, "notes.txt"), "not a trail");

        Assert.Equal(1, await ScanAsync(app));

        var item = Assert.Single(await WaitingAsync(browser));
        Assert.Contains("/", item.GetProperty("path").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_malformed_file_shows_the_parsers_message_and_can_only_be_ignored()
    {
        var (app, browser, folder, march, _) = await StartAsync();
        await using var _ = app;
        await File.WriteAllTextAsync(Path.Combine(folder, "broken.gpx"), "<gpx><trk><trkseg>");
        await ScanAsync(app);
        var item = Assert.Single(await WaitingAsync(browser));

        Assert.StartsWith("This file isn't a GPX file.", item.GetProperty("problem").GetString(), StringComparison.Ordinal);
        Assert.Equal(JsonValueKind.Null, item.GetProperty("suggestedTrip").ValueKind);
        var add = await browser.SendJsonAsync(HttpMethod.Post, $"/api/trail-imports/{item.GetProperty("id").GetInt32()}/add", new TrailImportAdd(march));
        Assert.Equal(HttpStatusCode.BadRequest, add.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await browser.SendJsonAsync(HttpMethod.Post, $"/api/trail-imports/{item.GetProperty("id").GetInt32()}/ignore")).StatusCode);
        Assert.Empty(await WaitingAsync(browser));
    }

    [Fact]
    public async Task A_file_already_added_from_a_trip_page_isnt_offered()
    {
        var (app, browser, folder, march, _) = await StartAsync();
        await using var _ = app;
        var gpx = Gpx(March15);
        await browser.GetJsonAsync("/api/session");
        using var upload = new HttpRequestMessage(HttpMethod.Post, $"/api/trips/{march}/trails?name=uploaded.gpx") { Content = new StringContent(gpx, Encoding.UTF8) };
        upload.Content.Headers.ContentType = new MediaTypeHeaderValue("application/gpx+xml");
        upload.Headers.Add("X-CSRF-Token", (await browser.GetJsonAsync("/api/session")).GetProperty("csrfToken").GetString());
        Assert.Equal(HttpStatusCode.OK, (await browser.SendAsync(upload)).StatusCode);

        await File.WriteAllTextAsync(Path.Combine(folder, "same.gpx"), gpx, new UTF8Encoding(false));

        Assert.Equal(0, await ScanAsync(app));
        Assert.Empty(await WaitingAsync(browser));
    }

    [Fact]
    public async Task A_moved_file_is_found_by_its_bytes_and_a_deleted_one_says_so()
    {
        var (app, browser, folder, march, _) = await StartAsync();
        await using var _ = app;
        await File.WriteAllTextAsync(Path.Combine(folder, "a.gpx"), Gpx(March15));
        await File.WriteAllTextAsync(Path.Combine(folder, "b.gpx"), Gpx(July2));
        await ScanAsync(app);
        var waiting = await WaitingAsync(browser);
        var a = waiting.Single(item => item.GetProperty("fileName").GetString() == "a.gpx").GetProperty("id").GetInt32();
        var b = waiting.Single(item => item.GetProperty("fileName").GetString() == "b.gpx").GetProperty("id").GetInt32();

        Directory.CreateDirectory(Path.Combine(folder, "sorted"));
        File.Move(Path.Combine(folder, "a.gpx"), Path.Combine(folder, "sorted", "a.gpx"));
        File.Delete(Path.Combine(folder, "b.gpx"));

        Assert.Equal(HttpStatusCode.OK, (await browser.SendJsonAsync(HttpMethod.Post, $"/api/trail-imports/{a}/add", new TrailImportAdd(march))).StatusCode);
        var gone = await browser.SendJsonAsync(HttpMethod.Post, $"/api/trail-imports/{b}/add", new TrailImportAdd(march));
        Assert.Equal(HttpStatusCode.BadRequest, gone.StatusCode);
        Assert.Contains("no longer in the import folder", await gone.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_background_service_reads_the_folder_when_the_server_starts()
    {
        var data = Directory.CreateTempSubdirectory("fibotrail-test-").FullName;
        var folder = Directory.CreateDirectory(Path.Combine(data, "import")).FullName;
        await File.WriteAllTextAsync(Path.Combine(folder, "waiting.gpx"), Gpx(March15));

        await using var app = await TestApp.StartAsync(data, trailImport: folder);

        var found = false;
        for (var attempt = 0; attempt < 50 && !found; attempt++)
        {
            found = await app.WithDbAsync(db => db.TrailImports.AnyAsync());
            if (!found)
            {
                await Task.Delay(100);
            }
        }

        Assert.True(found, "The service didn't record the file within 5 seconds of starting.");
    }
}

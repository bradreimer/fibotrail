using System.Net;
using System.Text;
using System.Text.Json;
using Fibotrail.Server.Data;
using Fibotrail.Server.Trails;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Fibotrail.Server.Tests;

/// <summary>The watched folder of GPX files. See docs/specs/gps-trails.md#watched-folder.</summary>
public class TrailImportTests
{
    private static readonly DateTime March15 = new(2027, 3, 15, 9, 0, 0);
    private static readonly DateTime July3 = new(2027, 7, 3, 9, 0, 0);

    /// <summary>14:00 UTC on the Orlando trip's first day.</summary>
    private static readonly DateTime March15Utc = new(2027, 3, 15, 14, 0, 0, DateTimeKind.Utc);

    private static byte[] Walk(DateTime start, int points = 101) => Encoding.UTF8.GetBytes(TrailTests.Gpx(TrailTests.Walk(start, points)));

    /// <summary>Starts with two added trips, Orlando in March and Lakeside in July, and an empty import folder.</summary>
    private static async Task<(TestApp App, Browser Browser, int Orlando, int Lakeside)> StartAsync(string? folder = null, Fibotrail.Immich.Tests.FakeImmichServer? immich = null)
    {
        var app = await TestApp.StartAsync(folder, immich);
        var browser = await app.SignedInBrowserAsync();
        if (folder is null)
        {
            app.Immich.Assets.AddRange(TripLibrary.AtHome());
            app.Immich.Assets.AddRange(TripLibrary.Trip(March15, 4, 40));
            app.Immich.Assets.AddRange(TripLibrary.Trip(July3, 3, 30, 44.0, -73.0, "Lakeside", "Vermont"));
            browser = await TripLibrary.ScanAndConfirmHomeAsync(app);
            foreach (var id in await app.WithDbAsync(db => db.Trips.Select(trip => trip.Id).ToListAsync()))
            {
                Assert.Equal(HttpStatusCode.NoContent, (await browser.SendJsonAsync(HttpMethod.Post, $"/api/trips/{id}/decision", new { action = "add" })).StatusCode);
            }
        }

        var trips = await app.WithDbAsync(db => db.Trips.OrderBy(trip => trip.StartDate).Select(trip => trip.Id).ToListAsync());
        Directory.CreateDirectory(app.Settings.TrailImportDirectory);
        return (app, browser, trips[0], trips[1]);
    }

    private static Task<int> ScanFolderAsync(TestApp app) =>
        app.App.Services.GetRequiredService<TrailImportFolder>().ScanAsync(CancellationToken.None);

    private static async Task<string> DropAsync(TestApp app, string relativePath, byte[] file)
    {
        var path = Path.Combine(app.Settings.TrailImportDirectory, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, file);
        return path;
    }

    private static async Task<List<JsonElement>> FilesAsync(Browser browser)
    {
        var list = await browser.GetJsonAsync("/api/trail-imports");
        Assert.True(list.GetProperty("enabled").GetBoolean());
        return [.. list.GetProperty("files").EnumerateArray()];
    }

    [Fact]
    public async Task With_no_folder_the_import_is_off_and_lists_nothing()
    {
        await using var app = await TestApp.StartAsync();
        var browser = await app.SignedInBrowserAsync();

        Assert.Equal(0, await ScanFolderAsync(app));
        var list = await browser.GetJsonAsync("/api/trail-imports");

        Assert.False(list.GetProperty("enabled").GetBoolean());
        Assert.Empty(list.GetProperty("files").EnumerateArray());
        Assert.False(Directory.Exists(app.Settings.TrailImportDirectory));
    }

    [Fact]
    public async Task A_new_file_is_offered_with_its_dates_distance_and_the_trip_it_overlaps()
    {
        var (app, browser, orlando, _) = await StartAsync();
        await using var _ = app;
        await DropAsync(app, "2027-03-15.gpx", Walk(March15Utc));

        Assert.Equal(1, await ScanFolderAsync(app));

        var file = Assert.Single(await FilesAsync(browser));
        Assert.Equal("2027-03-15.gpx", file.GetProperty("name").GetString());
        Assert.Equal(March15Utc, file.GetProperty("startUtc").GetDateTime().ToUniversalTime());
        Assert.Equal(0.7, file.GetProperty("distanceKm").GetDouble(), 2);
        Assert.Equal(101, file.GetProperty("pointCount").GetInt32());
        Assert.Equal(orlando, file.GetProperty("suggested").GetProperty("id").GetInt32());
        Assert.Equal(JsonValueKind.Null, file.GetProperty("problem").ValueKind);
    }

    [Fact]
    public async Task A_file_that_overlaps_no_trip_has_no_suggestion()
    {
        var (app, browser, _, _) = await StartAsync();
        await using var _ = app;
        await DropAsync(app, "winter.gpx", Walk(new DateTime(2027, 12, 1, 14, 0, 0, DateTimeKind.Utc)));
        await ScanFolderAsync(app);

        Assert.Equal(JsonValueKind.Null, Assert.Single(await FilesAsync(browser)).GetProperty("suggested").ValueKind);
    }

    [Fact]
    public async Task A_renamed_or_moved_file_is_offered_once_under_its_new_name()
    {
        var (app, browser, _, _) = await StartAsync();
        await using var _ = app;
        var path = await DropAsync(app, "day1.gpx", Walk(March15Utc));
        await ScanFolderAsync(app);

        File.Move(path, Path.Combine(Directory.CreateDirectory(Path.Combine(app.Settings.TrailImportDirectory, "orlando")).FullName, "monday.gpx"));
        Assert.Equal(0, await ScanFolderAsync(app));

        var file = Assert.Single(await FilesAsync(browser));
        Assert.Equal("monday.gpx", file.GetProperty("name").GetString());
        Assert.Equal("orlando/monday.gpx", file.GetProperty("path").GetString());
    }

    [Fact]
    public async Task The_same_file_in_two_subfolders_is_offered_once()
    {
        var (app, browser, _, _) = await StartAsync();
        await using var _ = app;
        var file = Walk(March15Utc);
        await DropAsync(app, "a/day1.gpx", file);
        await DropAsync(app, "b/copy.GPX", file);

        Assert.Equal(1, await ScanFolderAsync(app));

        Assert.Equal("a/day1.gpx", Assert.Single(await FilesAsync(browser)).GetProperty("path").GetString());
    }

    [Fact]
    public async Task Only_gpx_files_are_read()
    {
        var (app, browser, _, _) = await StartAsync();
        await using var _ = app;
        await DropAsync(app, "notes.txt", Walk(March15Utc));
        await DropAsync(app, "raw.bin", [1, 2, 3]);

        Assert.Equal(0, await ScanFolderAsync(app));
        Assert.Empty(await FilesAsync(browser));
    }

    [Fact]
    public async Task A_malformed_file_shows_the_parsers_message_and_can_only_be_ignored()
    {
        var (app, browser, orlando, _) = await StartAsync();
        await using var _ = app;
        await DropAsync(app, "broken.gpx", Encoding.UTF8.GetBytes("<gpx><trk>"));
        await ScanFolderAsync(app);

        var file = Assert.Single(await FilesAsync(browser));
        Assert.False(string.IsNullOrEmpty(file.GetProperty("problem").GetString()));
        var id = file.GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.SendJsonAsync(HttpMethod.Post, $"/api/trail-imports/{id}/add", new { tripId = orlando })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await browser.SendJsonAsync(HttpMethod.Post, $"/api/trail-imports/{id}/ignore")).StatusCode);
        Assert.Empty(await FilesAsync(browser));
    }

    [Fact]
    public async Task Add_to_trip_adds_the_trail_and_leaves_the_folder_unchanged_after_a_restart()
    {
        var (app, browser, orlando, _) = await StartAsync();
        var bytes = Walk(March15Utc);
        var path = await DropAsync(app, "2027-03-15.gpx", bytes);
        var written = File.GetLastWriteTimeUtc(path);
        await ScanFolderAsync(app);
        var id = Assert.Single(await FilesAsync(browser)).GetProperty("id").GetInt32();

        var response = await browser.SendJsonAsync(HttpMethod.Post, $"/api/trail-imports/{id}/add", new { tripId = orlando });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(await FilesAsync(browser));
        var trail = await app.WithDbAsync(db => db.Trails.AsNoTracking().SingleAsync());
        Assert.Equal(bytes, await File.ReadAllBytesAsync(Path.Combine(app.Settings.TrailDirectory, trail.FileName)));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(path));
        Assert.Equal(written, File.GetLastWriteTimeUtc(path));
        Assert.Single(Directory.GetFiles(app.Settings.TrailImportDirectory, "*", SearchOption.AllDirectories));

        var folder = app.Settings.DataDirectory;
        var immich = app.Immich;
        await app.StopAsync();
        var (restarted, again, _, _) = await StartAsync(folder, immich);
        await using var __ = restarted;
        await ScanFolderAsync(restarted);
        Assert.Empty(await FilesAsync(again));
        Assert.Single((await again.GetJsonAsync($"/api/trips/{orlando}/trails")).EnumerateArray());
    }

    [Fact]
    public async Task Choose_trip_adds_the_file_to_another_added_trip()
    {
        var (app, browser, orlando, lakeside) = await StartAsync();
        await using var _ = app;
        await DropAsync(app, "2027-03-15.gpx", Walk(March15Utc));
        await ScanFolderAsync(app);
        var id = Assert.Single(await FilesAsync(browser)).GetProperty("id").GetInt32();

        Assert.Equal(HttpStatusCode.OK, (await browser.SendJsonAsync(HttpMethod.Post, $"/api/trail-imports/{id}/add", new { tripId = lakeside })).StatusCode);

        Assert.Single((await browser.GetJsonAsync($"/api/trips/{lakeside}/trails")).EnumerateArray());
        Assert.Empty((await browser.GetJsonAsync($"/api/trips/{orlando}/trails")).EnumerateArray());
    }

    [Fact]
    public async Task A_trip_that_isnt_in_the_library_is_refused()
    {
        var (app, browser, orlando, _) = await StartAsync();
        await using var _ = app;
        await DropAsync(app, "2027-03-15.gpx", Walk(March15Utc));
        await ScanFolderAsync(app);
        var id = Assert.Single(await FilesAsync(browser)).GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.NoContent, (await browser.SendJsonAsync(HttpMethod.Post, $"/api/trips/{orlando}/decision", new { action = "ignore" })).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await browser.SendJsonAsync(HttpMethod.Post, $"/api/trail-imports/{id}/add", new { tripId = orlando })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.SendJsonAsync(HttpMethod.Post, $"/api/trail-imports/{id}/add", new { tripId = 9999 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await browser.SendJsonAsync(HttpMethod.Post, "/api/trail-imports/9999/add", new { tripId = orlando })).StatusCode);
    }

    [Fact]
    public async Task An_ignored_file_stays_hidden_after_a_restart_and_a_rename()
    {
        var (app, browser, _, _) = await StartAsync();
        var path = await DropAsync(app, "day1.gpx", Walk(March15Utc));
        await ScanFolderAsync(app);
        var id = Assert.Single(await FilesAsync(browser)).GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.NoContent, (await browser.SendJsonAsync(HttpMethod.Post, $"/api/trail-imports/{id}/ignore")).StatusCode);

        var folder = app.Settings.DataDirectory;
        var immich = app.Immich;
        await app.StopAsync();
        var (restarted, again, _, _) = await StartAsync(folder, immich);
        await using var _ = restarted;
        File.Move(path, Path.Combine(restarted.Settings.TrailImportDirectory, "renamed.gpx"));

        Assert.Equal(0, await ScanFolderAsync(restarted));
        Assert.Empty(await FilesAsync(again));
    }

    [Fact]
    public async Task A_file_already_added_from_a_trip_page_isnt_offered()
    {
        var (app, browser, orlando, _) = await StartAsync();
        await using var _ = app;
        var bytes = Walk(March15Utc);
        var trails = app.App.Services.CreateScope().ServiceProvider.GetRequiredService<TrailStore>();
        Assert.Equal(TrailOutcome.Done, (await trails.AddAsync(orlando, "upload.gpx", bytes, CancellationToken.None)).Outcome);
        await DropAsync(app, "same.gpx", bytes);

        Assert.Equal(0, await ScanFolderAsync(app));
        Assert.Empty(await FilesAsync(browser));
    }

    [Fact]
    public async Task A_file_taken_out_of_the_folder_isnt_offered()
    {
        var (app, browser, _, _) = await StartAsync();
        await using var _ = app;
        var path = await DropAsync(app, "day1.gpx", Walk(March15Utc));
        await ScanFolderAsync(app);
        File.Delete(path);

        Assert.Empty(await FilesAsync(browser));
        Assert.Equal(1, await app.WithDbAsync(db => db.TrailImports.CountAsync(row => row.State == TrailImportState.Waiting)));
    }
}

using System.Net;
using System.Text.Json;

namespace Fibotrail.Server.Tests;

/// <summary>The Pairs game's routes. See docs/specs/pairs-game.md.</summary>
public class PairsGameTests
{
    private const string Today = "2026-11-20";

    private static async Task<(TestApp App, Browser Browser)> StartAsync(int added = 6)
    {
        var app = await TestApp.StartAsync();
        app.Time.Advance(TimeSpan.FromDays(5));
        app.Immich.Assets.AddRange(TripLibrary.AtHome());
        for (var month = 1; month <= 6; month++)
        {
            app.Immich.Assets.AddRange(TripLibrary.Trip(new DateTime(2027, month * 2, 10, 9, 0, 0), 3, 20, 48.85, 2.35, "Paris", "Île-de-France", "France"));
        }

        var browser = await TripLibrary.ScanAndConfirmHomeAsync(app);
        foreach (var trip in (await TripLibrary.TripsAsync(app)).Take(added))
        {
            Assert.Equal(HttpStatusCode.NoContent, (await browser.SendJsonAsync(HttpMethod.Post, $"/api/trips/{trip.Id}/decision", new { action = "add" })).StatusCode);
        }

        return (app, browser);
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(Browser browser, object turns)
    {
        var response = await browser.SendJsonAsync(HttpMethod.Post, "/api/games/pairs/results", new { date = Today, turns });
        return (response.StatusCode, JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone());
    }

    private static int[][] Solve(JsonElement puzzle) =>
        [.. puzzle.GetProperty("cards").EnumerateArray()
            .Select((card, at) => (Pair: card.GetProperty("pair").GetInt32(), At: at))
            .GroupBy(card => card.Pair)
            .Select(pair => pair.Select(card => card.At).ToArray())];

    [Fact]
    public async Task With_too_few_trips_the_puzzle_says_how_many_are_needed()
    {
        var (app, browser) = await StartAsync(added: 3);
        await using var _ = app;

        var puzzle = await browser.GetJsonAsync($"/api/games/pairs/puzzle?date={Today}");

        Assert.Equal(1, puzzle.GetProperty("tripsNeeded").GetInt32());
        Assert.Empty(puzzle.GetProperty("cards").EnumerateArray());
    }

    [Fact]
    public async Task A_solved_deal_is_stored_once_and_shows_the_album()
    {
        var (app, browser) = await StartAsync();
        await using var _ = app;
        var puzzle = await browser.GetJsonAsync($"/api/games/pairs/puzzle?date={Today}");
        var turns = Solve(puzzle);
        var names = (await TripLibrary.TripsAsync(app)).Select(trip => trip.Name);
        Assert.All(names, name => Assert.DoesNotContain(name, puzzle.GetRawText(), StringComparison.Ordinal));
        Assert.Equal(12, puzzle.GetProperty("cards").GetArrayLength());

        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(browser, turns.Skip(1))).Status);
        var (status, result) = await SendAsync(browser, turns);
        var (_, again) = await SendAsync(browser, turns.Prepend([turns[0][0], turns[1][0]]));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(6, result.GetProperty("turns").GetInt32());
        Assert.Equal(6, again.GetProperty("turns").GetInt32());
        Assert.Equal("Fibotrail Pairs #2 6 turns", result.GetProperty("share").GetString());
        Assert.Equal(6, result.GetProperty("album").GetArrayLength());
        Assert.All(result.GetProperty("album").EnumerateArray(), row => Assert.Equal(2, row.GetProperty("photos").GetArrayLength()));
        var replay = await browser.GetJsonAsync($"/api/games/pairs/puzzle?date={Today}");
        Assert.Equal(6, replay.GetProperty("result").GetProperty("turns").GetInt32());
    }
}

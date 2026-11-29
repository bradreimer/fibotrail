using System.Net;
using Fibotrail.Server.Hosting;
using Microsoft.Extensions.Configuration;

namespace Fibotrail.Server.Tests;

public class BuildInfoTests
{
    private const string Sha = "88b2ecb0f1d2c3b4a5968778695a4b3c2d1e0f12";

    private static IConfiguration Configuration(params (string Name, string? Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(pair => pair.Name, pair => pair.Value)).Build();

    [Fact]
    public void A_release_image_reports_its_version_and_commit()
    {
        var build = BuildInfo.From(Configuration((BuildInfo.VersionVariable, "0.8.0"), (BuildInfo.CommitVariable, Sha)));

        Assert.Equal(new BuildInfo("0.8.0", Sha), build);
    }

    [Fact]
    public void A_build_from_source_reports_dev_and_no_commit()
    {
        Assert.Equal(new BuildInfo("dev", null), BuildInfo.From(Configuration()));
        Assert.Equal(new BuildInfo("dev", null), BuildInfo.From(Configuration((BuildInfo.VersionVariable, ""), (BuildInfo.CommitVariable, "  "))));
    }

    [Fact]
    public async Task The_version_route_answers_a_signed_in_browser_and_needs_a_session()
    {
        await using var app = await TestApp.StartAsync();

        var version = await (await app.SignedInBrowserAsync()).GetJsonAsync("/api/version");

        Assert.Equal("dev", version.GetProperty("version").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, version.GetProperty("commit").ValueKind);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.NewBrowser().GetAsync("/api/version", asPage: false)).StatusCode);
    }
}

using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Orleans;
using Turbo.Admin.Api;
using Turbo.Gamedata.Api;
using Turbo.Tests.Support;
using Turbo.Web.Api;
using Turbo.Web.Configuration;
using Turbo.WebApi;
using Turbo.WebApi.Docs;
using Xunit;

namespace Turbo.Tests.WebApi;

/// <summary>
/// The public API's document (<c>Turbo.Main api-docs</c>, served at <c>/api/public/api-docs</c>):
/// written from the routes without a hotel behind them, it lists every Habbo-compatible and
/// wired route and nothing of the panel's, the site's own or a plugin's, and the address answers
/// the file the build wrote, or 404 where there is none. Beside it is the page of the same
/// routes, which the address answers a browser.
/// </summary>
public sealed class ApiDocumentTests : IDisposable
{
    /// <summary>
    /// What is under <c>/api</c> on the public set and left out of the document on purpose: the
    /// site's own routes (its pages call them, with a session) and whatever plugins answer.
    /// </summary>
    private static readonly string[] UNDOCUMENTED =
    [
        "/api/public/auth/",
        "/api/public/account",
        "/api/public/config",
        "/api/public/me",
        "/api/public/names/",
        "/api/public/sign-up",
        "/api/public/sign-out",
        "/api/public/play",
        "/api/public/version",
        "/api/plugins/",
        "/.well-known/",
    ];

    private readonly string _folder = Path.Combine(
        Path.GetTempPath(),
        $"turbo-api-docs-{Guid.NewGuid():N}"
    );

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string File => Path.Combine(_folder, "api-docs.json");

    private string Page => Path.Combine(_folder, "api-docs.html");

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    /// <summary>The services <c>Turbo.Main</c> hands the command: the route sets its modules registered.</summary>
    private static ServiceCollection Registered()
    {
        var services = new ServiceCollection();

        services.AddSingleton<IWebApiRoutes, AdminApiRoutes>();
        services.AddSingleton<IWebApiRoutes, GamedataRoutes>();
        services.AddSingleton<IWebApiRoutes, PublicApiRoutes>();

        return services;
    }

    private async Task<JsonObject> WriteAsync()
    {
        await ApiDocsCommand.WriteAsync(Registered(), "1.2.3", File, Ct);

        return JsonNode.Parse(await System.IO.File.ReadAllTextAsync(File, Ct))!.AsObject();
    }

    [Fact]
    public async Task TheDocument_ListsEveryPublicRoute_AndNothingOfThePanelOrTheSite()
    {
        var document = await WriteAsync();
        var paths = document["paths"]!.AsObject();

        document["openapi"]!.GetValue<string>().Should().Be("3.1.0");
        document["info"]!["version"]!.GetValue<string>().Should().Be("1.2.3");

        var routes = await WebApiRouteTable.OfDocumentedAsync([
            new PublicApiRoutes(new DescribeOnlyServices(), Defaults()),
        ]);
        var expected = routes
            .Where(route =>
                !route.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains("OPTIONS")
            )
            .Select(route => "/" + route.RoutePattern.RawText!.TrimStart('/'))
            .Where(address => !UNDOCUMENTED.Any(address.StartsWith))
            .Select(address => address.Replace(":int", string.Empty))
            .Distinct()
            .ToArray();

        // A new public route that says nothing of itself fails here: give it a WithApiDoc.
        expected.Should().NotBeEmpty();
        paths.Select(path => path.Key).Should().BeEquivalentTo(expected);
        paths
            .Select(path => path.Key)
            .Should()
            .OnlyContain(address => address.StartsWith("/api/public/"))
            .And.NotContain(address => UNDOCUMENTED.Any(address.StartsWith));

        foreach (var (address, methods) in paths)
        foreach (var (method, operation) in methods!.AsObject())
        {
            operation!["summary"]!
                .GetValue<string>()
                .Should()
                .NotBeNullOrWhiteSpace($"{method} {address} says what it answers");
            operation["responses"]!["200"].Should().NotBeNull();
        }
    }

    [Fact]
    public async Task TheDocument_DescribesAnAnswersFields_ARoutesParameters_AndTheKeyItAsksFor()
    {
        var document = await WriteAsync();
        var paths = document["paths"]!;

        var badges = paths["/api/public/users/{id}/badges"]!["get"]!;

        badges["responses"]!["200"]!["content"]!["application/json"]!["schema"]!["items"]!["$ref"]!
            .GetValue<string>()
            .Should()
            .Be("#/components/schemas/PublicApiBadge");
        document["components"]!["schemas"]!["PublicApiBadge"]!["properties"]!
            .AsObject()
            .Select(property => property.Key)
            .Should()
            .Equal("code", "name", "description");

        var byName = paths["/api/public/users"]!["get"]!["parameters"]![0]!;

        byName["name"]!.GetValue<string>().Should().Be("name");
        byName["in"]!.GetValue<string>().Should().Be("query");
        byName["required"]!.GetValue<bool>().Should().BeTrue();

        var value = paths[
            "/api/public/rooms/{roomId}/variables/{scope}/{variableName}/{targetKind}/{entityId}"
        ]!;

        value["get"]!["parameters"]![0]!["schema"]!["type"]!
            .GetValue<string>()
            .Should()
            .Be("integer");
        value["get"]!["security"]![0]!.AsObject().Should().ContainKey("WiredReadKey");
        value["put"]!["security"]![0]!.AsObject().Should().ContainKey("WiredWriteKey");
        document["components"]!["securitySchemes"]!["WiredWriteKey"]!["name"]!
            .GetValue<string>()
            .Should()
            .Be("X-Wired-Write-Key");
    }

    [Fact]
    public async Task WritingTheDocumentAgain_LeavesAnUnchangedFileAlone()
    {
        await WriteAsync();

        var written = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        System.IO.File.SetLastWriteTimeUtc(File, written);
        System.IO.File.SetLastWriteTimeUtc(Page, written);
        await WriteAsync();

        System.IO.File.GetLastWriteTimeUtc(File).Should().Be(written);
        System.IO.File.GetLastWriteTimeUtc(Page).Should().Be(written);
    }

    [Fact]
    public async Task ThePage_ShowsEveryRouteOfTheDocument_WithItsParametersItsAnswerAndItsKey()
    {
        var document = await WriteAsync();
        var page = await System.IO.File.ReadAllTextAsync(Page, Ct);

        page.Should().StartWith("<!doctype html>").And.Contain("<h1>Turbo public API</h1>");
        page.Should().Contain("Version 1.2.3");

        foreach (var (address, methods) in document["paths"]!.AsObject())
        foreach (var (method, _) in methods!.AsObject())
            page.Should()
                .Contain(
                    $"<span class=\"method {method}\">{method.ToUpperInvariant()}</span>"
                        + $"<span class=\"address\">{address}</span>"
                );

        // A route's answer links to its fields, a list's fields are named through the list, and
        // a type written once inside another (the marketplace's wall items) is followed.
        page.Should().Contain("list of <a href=\"#answer-publicapibadge\">PublicApiBadge</a>");
        page.Should().Contain("<article id=\"answer-publicapibadge\">");
        page.Should().Contain("<code>selectedBadges[].code</code></td><td>text</td>");
        page.Should().Contain("<code>wallItemData[].item</code>");
        page.Should().Contain("<code>name</code></td><td>query</td><td>text</td>");
        page.Should().Contain("<a href=\"#keys\"><code>X-Wired-Write-Key</code></a>");
        page.Should().NotContain("<script");
    }

    [Fact]
    public void ThePage_WritesWhatARouteSaysOfItselfAsText_NeverAsMarkup()
    {
        var route = new JsonObject
        {
            ["tags"] = new JsonArray("<b>Tag</b>"),
            ["summary"] = "Answers <script>alert(1)</script> & more.",
            ["responses"] = new JsonObject { ["200"] = new JsonObject() },
        };
        var document = new JsonObject
        {
            ["openapi"] = "3.1.0",
            ["info"] = new JsonObject { ["title"] = "A <i>title</i>", ["version"] = "1" },
            ["tags"] = new JsonArray(new JsonObject { ["name"] = "<b>Tag</b>" }),
            ["paths"] = new JsonObject
            {
                ["/api/public/\"x\""] = new JsonObject { ["get"] = route },
            },
        };

        var page = ApiDocumentPage.Render(document);

        page.Should().NotContain("<script>").And.NotContain("<b>").And.NotContain("<i>");
        page.Should().Contain("Answers &lt;script&gt;alert(1)&lt;/script&gt; &amp; more.");
    }

    [Fact]
    public async Task TheDocsAddress_AnswersTheFileTheBuildWrote_And404WithoutOne()
    {
        var port = TestPorts.Free();
        var fakes = new Fakes();
        using var db = new SqliteDb();
        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
        IHostedService server = PublicApiHost.Build(
            $"http://127.0.0.1:{port}",
            new WebConfig
            {
                Enabled = true,
                PublicApi = new PublicApiConfig { DocsFile = File },
            },
            db,
            fakes.Create<IGrainFactory>(),
            TimeProvider.System,
            fakes
        );

        await server.StartAsync(Ct);

        try
        {
            using var missing = await http.GetAsync("/api/public/api-docs", Ct);

            missing.StatusCode.Should().Be(HttpStatusCode.NotFound);

            var document = await WriteAsync();
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/public/api-docs");

            request.Headers.Add("Origin", "https://fansite.example.com");

            using var served = await http.SendAsync(request, Ct);

            served.StatusCode.Should().Be(HttpStatusCode.OK);
            served.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
            served.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal("*");
            JsonNode
                .DeepEquals(JsonNode.Parse(await served.Content.ReadAsStringAsync(Ct)), document)
                .Should()
                .BeTrue();
            document["paths"]!.AsObject().Should().ContainKey("/api/public/api-docs");
            served.Headers.Vary.Should().Contain("Accept");

            // A browser names text/html among what it takes, and is answered the page.
            using var browser = new HttpRequestMessage(HttpMethod.Get, "/api/public/api-docs");

            browser.Headers.Add("Accept", "text/html,application/xhtml+xml,*/*;q=0.8");

            using var page = await http.SendAsync(browser, Ct);

            page.StatusCode.Should().Be(HttpStatusCode.OK);
            page.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
            (await page.Content.ReadAsStringAsync(Ct))
                .Should()
                .Be(await System.IO.File.ReadAllTextAsync(Page, Ct));

            // A hotel that wrote its own document and no page: the browser gets the document.
            System.IO.File.Delete(Page);

            using var again = new HttpRequestMessage(HttpMethod.Get, "/api/public/api-docs");

            again.Headers.Add("Accept", "text/html");

            using var pageless = await http.SendAsync(again, Ct);

            pageless.StatusCode.Should().Be(HttpStatusCode.OK);
            pageless.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
        }
        finally
        {
            await server.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public void TheCommandLine_NeedsAFileToWrite_AndLeavesTheRestToTheHost()
    {
        ApiDocsCommandLine.IsApiDocsCommand(["API-DOCS"]).Should().BeTrue();
        ApiDocsCommandLine.IsApiDocsCommand(["migrate"]).Should().BeFalse();
        ApiDocsCommandLine.IsApiDocsCommand([]).Should().BeFalse();

        var options = ApiDocsCommandLine.Parse(["api-docs", "--out", "docs.json", "--Turbo:X=1"]);

        options.OutPath.Should().Be("docs.json");
        options.Error.Should().BeNull();
        options.HostArgs.Should().Equal("--Turbo:X=1");

        ApiDocsCommandLine.Parse(["api-docs"]).Error.Should().NotBeNull();
        ApiDocsCommandLine.Parse(["api-docs", "--out"]).Error.Should().NotBeNull();
        ApiDocsCommandLine
            .Parse(["api-docs", "--help"])
            .Should()
            .Match<ApiDocsCommandOptions>(x => x.Help && x.Error == null);
    }

    private static Microsoft.Extensions.Options.IOptions<WebConfig> Defaults() =>
        Microsoft.Extensions.Options.Options.Create(new WebConfig());
}

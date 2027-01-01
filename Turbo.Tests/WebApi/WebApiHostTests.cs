using System.Net;
using System.Net.Http;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Tests.Support;
using Turbo.WebApi;
using Xunit;

namespace Turbo.Tests.WebApi;

/// <summary>
/// The hotel's one web host: every enabled route set is served on the one address, a set that is
/// off is not there at all, what a set asks for itself (a CORS policy) does not reach another
/// set's routes, a route that throws is logged and answered a bare 500, and who sends an upload the
/// host refuses still reads why.
/// </summary>
public sealed class WebApiHostTests : IAsyncDisposable
{
    private const string PANEL = "https://panel.example.com";

    private readonly int _port = TestPorts.Free();
    private readonly CapturingLogger<WebApiHost> _log = new();
    private readonly HttpClient _http;
    private WebApiHost? _host;

    public WebApiHostTests() =>
        _http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{_port}") };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        _http.Dispose();

        if (_host is { } host)
        {
            await host.StopAsync(CancellationToken.None);
            await host.DisposeAsync();
        }
    }

    [Fact]
    public async Task EveryEnabledSet_IsServedOnTheOneAddress_AndASetThatIsOffIsNotThere()
    {
        await StartAsync(
            new Routes("first", "/api/first"),
            new Routes("second", "/second"),
            new Routes("off", "/api/off", enabled: false)
        );

        (await _http.GetStringAsync("/api/first/ping", Ct)).Should().Be("first");
        (await _http.GetStringAsync("/second/ping", Ct)).Should().Be("second");
        (await _http.GetAsync("/api/off/ping", Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        _host!.Endpoints.Select(x => x.RoutePattern.RawText).Should().NotContain("/api/off/ping");
    }

    [Fact]
    public async Task WithNoSetEnabled_TheHostDoesNotListen()
    {
        await StartAsync(new Routes("off", "/api/off", enabled: false));

        var call = () => _http.GetAsync("/api/off/ping", Ct);

        await call.Should().ThrowAsync<HttpRequestException>();
        _host!.Endpoints.Should().BeEmpty();
    }

    [Fact]
    public async Task ASetsCorsPolicy_AnswersItsOwnRoutesOnly()
    {
        await StartAsync(
            new Routes("panel", "/api/panel", allowedOrigin: PANEL),
            new Routes("plain", "/api/plain")
        );

        (await AllowedOriginAsync(HttpMethod.Get, "/api/panel/ping", PANEL)).Should().Be(PANEL);
        (await AllowedOriginAsync(HttpMethod.Get, "/api/panel/ping", "https://evil.example"))
            .Should()
            .BeNull("the set names the one origin it answers");
        (await AllowedOriginAsync(HttpMethod.Get, "/api/plain/ping", PANEL))
            .Should()
            .BeNull("another set's policy is not this set's");

        // A browser asks first (a preflight); the set's policy answers for its own routes.
        (await AllowedOriginAsync(HttpMethod.Options, "/api/panel/ping", PANEL))
            .Should()
            .Be(PANEL);
        (await AllowedOriginAsync(HttpMethod.Options, "/api/plain/ping", PANEL)).Should().BeNull();
    }

    [Fact]
    public async Task ARouteThatThrows_IsLogged_AndAnsweredABare500()
    {
        await StartAsync(new Routes("first", "/api/first"));

        using var response = await _http.GetAsync("/api/first/boom", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        (await response.Content.ReadAsStringAsync(Ct)).Should().BeEmpty();
        _log.Entries.Where(x => x.Level >= LogLevel.Error)
            .Should()
            .ContainSingle()
            .Which.Message.Should()
            .Contain("/api/first/boom");
    }

    /// <summary>
    /// HttpClient writes the whole body before it reads, and this one is over what Kestrel takes by
    /// itself (30 MB) and what the route takes: closing the connection on it would be a broken pipe.
    /// </summary>
    [Theory]
    [InlineData("/api/first/upload", HttpStatusCode.BadRequest, "An upload is at most 1 MB.")]
    [InlineData("/api/first/closed", HttpStatusCode.Unauthorized, "Sign in first.")]
    public async Task WhoSendsARefusedUpload_ReadsWhy(
        string path,
        HttpStatusCode status,
        string why
    )
    {
        await StartAsync(new Routes("first", "/api/first"));

        using var body = new ByteArrayContent(new byte[33 * 1024 * 1024]);
        using var response = await _http.PostAsync(path, body, Ct);

        response.StatusCode.Should().Be(status);
        (await response.Content.ReadAsStringAsync(Ct)).Should().Be(why);
    }

    private async Task StartAsync(params IWebApiRoutes[] routes)
    {
        _host = TestWebHost.Build(
            $"http://127.0.0.1:{_port}",
            NullLoggerFactory.Instance,
            _log,
            routes
        );
        await _host.StartAsync(Ct);
    }

    /// <summary>What the answer names as the origin that may read it; null when it names none.</summary>
    private async Task<string?> AllowedOriginAsync(HttpMethod method, string path, string origin)
    {
        using var request = new HttpRequestMessage(method, path);

        request.Headers.Add("Origin", origin);

        if (method == HttpMethod.Options)
            request.Headers.Add("Access-Control-Request-Method", "GET");

        using var response = await _http.SendAsync(request, Ct);

        return response.Headers.TryGetValues("Access-Control-Allow-Origin", out var values)
            ? values.Single()
            : null;
    }

    /// <summary>
    /// A set of routes under <paramref name="prefix"/>: one answers the set's name, one throws, one
    /// takes an upload of 1 MB at most and one refuses whatever it is sent.
    /// </summary>
    private sealed class Routes(
        string name,
        string prefix,
        bool enabled = true,
        string? allowedOrigin = null
    ) : IWebApiRoutes
    {
        public string Name => name;

        public bool Enabled => enabled;

        public bool Documented => false;

        public void AddServices(IServiceCollection services)
        {
            if (allowedOrigin is not null)
                services.AddCors(cors =>
                    cors.AddPolicy(name, policy => policy.WithOrigins(allowedOrigin))
                );
        }

        public void Map(IEndpointRouteBuilder root)
        {
            var group = root.MapGroup(prefix);

            if (allowedOrigin is not null)
                group.RequireCors(name);

            group.MapGet("/ping", () => name);
            group.MapGet("/boom", string () => throw new InvalidOperationException("boom"));
            group.MapPost("/upload", TakeUploadAsync);
            group.MapPost("/closed", () => Results.Text("Sign in first.", statusCode: 401));
        }

        /// <summary>Sets its own limit and answers in words what is over it, as the panel's uploads do.</summary>
        private static async Task<IResult> TakeUploadAsync(HttpContext http, CancellationToken ct)
        {
            http.Features.GetRequiredFeature<IHttpMaxRequestBodySizeFeature>().MaxRequestBodySize =
                1024 * 1024;

            try
            {
                await http.Request.Body.CopyToAsync(Stream.Null, ct);

                return Results.Text("taken");
            }
            catch (BadHttpRequestException ex)
                when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
            {
                return Results.Text("An upload is at most 1 MB.", statusCode: 400);
            }
        }
    }
}

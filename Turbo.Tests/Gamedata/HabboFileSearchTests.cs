using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Habbo;
using Turbo.Habbo.Libraries;
using Turbo.Primitives.Gamedata.Enums;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// The files Habbo has and lists nowhere, found by asking for one after the other: past gaps, up to
/// a run of misses, and never taking a question it does not answer for a file it has not.
/// </summary>
public sealed class HabboFileSearchTests
{
    private static readonly HabboFileLists.NumberedSet ICONS = HabboFileLists.NUMBERED.Single(x =>
        x.Kind == AssetBundleKind.CatalogIcon
    );

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Numbers_are_asked_for_past_the_highest_known_and_past_gaps()
    {
        var asked = new ConcurrentBag<int>();
        var (from, found, unanswered) = await HabboFileSearch.NumberedAsync(
            ICONS,
            [1, 2, 7],
            (number, _) =>
            {
                asked.Add(number);

                return Task.FromResult<bool?>(number is 8 or 20 or 60);
            },
            Ct
        );

        from.Should().Be(8);
        // 60 is further than 25 past the last one there.
        found.Should().Equal(8, 20);
        unanswered.Should().BeFalse();
        asked.Min().Should().Be(8);
    }

    [Fact]
    public async Task A_first_search_starts_at_the_first_number_and_goes_further_past_a_gap()
    {
        var (from, found, _) = await HabboFileSearch.NumberedAsync(
            ICONS,
            [],
            (number, _) => Task.FromResult<bool?>(number is 1 or 60),
            Ct
        );

        from.Should().Be(1);
        found.Should().Equal(1, 60);
    }

    [Fact]
    public async Task A_question_unanswered_ends_the_search_with_what_it_found()
    {
        var (_, found, unanswered) = await HabboFileSearch.NumberedAsync(
            ICONS,
            [1],
            (number, _) => Task.FromResult<bool?>(number == 4 ? null : true),
            Ct
        );

        found.Should().Equal(2, 3);
        unanswered.Should().BeTrue();
    }

    [Fact]
    public async Task Badge_levels_are_asked_for_until_two_in_a_row_are_missing()
    {
        string[] pictures = ["ACH_X3", "ACH_X5", "ACH_X8", "ACH_Y1"];
        var (found, unanswered) = await HabboFileSearch.BadgeLevelsAsync(
            [("ACH_X", 2), ("ACH_Y", 0), ("ACH_Z", 4)],
            (code, _) =>
                Task.FromResult<bool?>(
                    code.StartsWith("ACH_Z", StringComparison.Ordinal)
                        ? null
                        : pictures.Contains(code)
                ),
            Ct
        );

        found.Should().Equal("ACH_X3", "ACH_X5", "ACH_Y1");
        unanswered.Should().Be(1);
    }

    [Fact]
    public async Task A_refusal_is_no_answer_for_a_file_Habbo_says_it_has_not_with_a_404()
    {
        var habbo = new HabboGamedataClient(
            new Refusing(),
            NullLogger<HabboGamedataClient>.Instance
        );

        (await habbo.ExistsAsync("https://images.habbo.com/a.gif", Ct)).Should().BeFalse();
        (await habbo.ExistsAsync("https://images.habbo.com/a.gif", refusedIsNone: false, Ct))
            .Should()
            .BeNull();
    }

    /// <summary>A host that refuses whatever it is asked.</summary>
    private sealed class Refusing : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
    }
}

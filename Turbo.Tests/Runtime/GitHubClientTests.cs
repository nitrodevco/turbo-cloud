using System.Net;
using System.Net.Http;
using FluentAssertions;
using Turbo.Runtime.GitHub;
using Xunit;

namespace Turbo.Tests.Runtime;

/// <summary>
/// Following a branch of a linked repository: the commit the branch is at is what gets
/// downloaded, so a branch that moved is a new version to install.
/// </summary>
public sealed class GitHubClientTests
{
    private const string API = "https://github.test/api";
    private const string REPO = "acme/client";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_branch_is_the_commit_it_is_at_and_its_sources_are_that_commit()
    {
        var github = new FakeGitHub();
        github.Answers[$"/api/repos/{REPO}/branches/feature/render"] = (
            HttpStatusCode.OK,
            """
            {
              "name": "feature/render",
              "commit": {
                "sha": "0a1b2c3d",
                "html_url": "https://github.test/acme/client/commit/0a1b2c3d",
                "commit": { "committer": { "date": "2026-11-30T10:15:00Z" } }
              }
            }
            """u8.ToArray()
        );
        github.Answers[$"/api/repos/{REPO}/zipball/0a1b2c3d"] = (HttpStatusCode.OK, [1, 2, 3]);
        var client = new GitHubClient(new HttpClient(github), API + "/");

        var commit = await client.GetBranchAsync(REPO, "feature/render", "secret", Ct);
        using var sources = await client.DownloadSourcesAsync(REPO, commit.Sha, "secret", 1024, Ct);

        commit.Sha.Should().Be("0a1b2c3d");
        commit.HtmlUrl.Should().Be("https://github.test/acme/client/commit/0a1b2c3d");
        commit.CommittedAtUtc.Should().Be(new DateTime(2026, 11, 30, 10, 15, 0, DateTimeKind.Utc));
        sources.ToArray().Should().Equal(1, 2, 3);
        github.Authorizations.Should().Equal("Bearer secret", "Bearer secret");
    }

    [Fact]
    public async Task A_branch_the_repository_does_not_have_says_so()
    {
        var client = new GitHubClient(new HttpClient(new FakeGitHub()), API);

        var ask = () => client.GetBranchAsync(REPO, "gone", null, Ct);

        (await ask.Should().ThrowAsync<GitHubException>()).WithMessage(
            $"{REPO} has no branch gone."
        );
    }

    private sealed class FakeGitHub : HttpMessageHandler
    {
        public Dictionary<string, (HttpStatusCode Status, byte[] Body)> Answers { get; } = [];

        public List<string> Authorizations { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            if (request.Headers.Authorization is { } auth)
                Authorizations.Add(auth.ToString());

            return Task.FromResult(
                Answers.TryGetValue(request.RequestUri!.AbsolutePath, out var answer)
                    ? new HttpResponseMessage(answer.Status)
                    {
                        Content = new ByteArrayContent(answer.Body),
                    }
                    : new HttpResponseMessage(HttpStatusCode.NotFound)
            );
        }
    }
}

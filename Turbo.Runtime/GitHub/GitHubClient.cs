using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Turbo.Runtime.GitHub;

/// <summary>
/// GitHub's REST API at <paramref name="apiUrl"/>, for whatever the host installs from a linked
/// repository: the newest release or one by tag, the commit a branch is at, and the source
/// archive of any of them. What is installed is always the sources, never a built asset. A token,
/// when given, is sent to GitHub only: .NET drops it on the redirect to the archive's host.
/// </summary>
public sealed partial class GitHubClient(HttpClient http, string apiUrl)
{
    public const string USER_AGENT = "turbo-cloud";

    private readonly string _apiUrl = apiUrl.TrimEnd('/');

    /// <summary>
    /// <c>owner/repo</c> from <c>https://github.com/owner/repo(.git)</c>, <c>github.com/owner/repo</c>
    /// or <c>owner/repo</c>; null when it is none of them.
    /// </summary>
    public static string? ParseRepository(string? input)
    {
        var text = RepositoryPrefix().Replace(input?.Trim() ?? "", "");

        if (text.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
            text = text[..^4];

        var parts = text.Trim('/').Split('/');

        return
            parts.Length == 2
            && parts.All(p => NamePattern().IsMatch(p) && p is not "." and not "..")
            ? $"{parts[0]}/{parts[1]}"
            : null;
    }

    /// <summary>The newest release (<paramref name="tag"/> null) or the release tagged <paramref name="tag"/>.</summary>
    public async Task<GitHubRelease> GetReleaseAsync(
        string repository,
        string? tag,
        string? token,
        CancellationToken ct
    )
    {
        var path = tag is null
            ? $"/repos/{repository}/releases/latest"
            : $"/repos/{repository}/releases/tags/{Uri.EscapeDataString(tag)}";

        using var json = await GetAsync(
                path,
                repository,
                tag is null ? "release" : $"release tagged {tag}",
                tag is not null,
                token,
                ct
            )
            .ConfigureAwait(false);
        var root = json.RootElement;

        return new GitHubRelease(
            root.GetProperty("tag_name").GetString() ?? "",
            root.TryGetProperty("html_url", out var url) ? url.GetString() ?? "" : "",
            root.TryGetProperty("published_at", out var at) && at.ValueKind == JsonValueKind.String
                ? at.GetDateTime().ToUniversalTime()
                : null
        );
    }

    /// <summary>The commit <paramref name="branch"/> is at now.</summary>
    public async Task<GitHubCommit> GetBranchAsync(
        string repository,
        string branch,
        string? token,
        CancellationToken ct
    )
    {
        // A branch may have slashes in its name; they stay slashes in the path.
        var name = string.Join('/', branch.Split('/').Select(Uri.EscapeDataString));

        using var json = await GetAsync(
                $"/repos/{repository}/branches/{name}",
                repository,
                $"branch {branch}",
                true,
                token,
                ct
            )
            .ConfigureAwait(false);
        var commit = json.RootElement.GetProperty("commit");

        return new GitHubCommit(
            commit.GetProperty("sha").GetString() ?? "",
            commit.TryGetProperty("html_url", out var url) ? url.GetString() ?? "" : "",
            commit.TryGetProperty("commit", out var detail)
            && detail.TryGetProperty("committer", out var committer)
            && committer.ValueKind == JsonValueKind.Object
            && committer.TryGetProperty("date", out var at)
            && at.ValueKind == JsonValueKind.String
                ? at.GetDateTime().ToUniversalTime()
                : null
        );
    }

    /// <summary>
    /// The repository's files at <paramref name="reference"/> (a tag or a commit's hash), as
    /// GitHub zips them (every file under one top folder), no more than <paramref name="limit"/>
    /// bytes.
    /// </summary>
    public async Task<MemoryStream> DownloadSourcesAsync(
        string repository,
        string reference,
        string? token,
        long limit,
        CancellationToken ct
    )
    {
        var tooLarge = $"The sources of {reference} are larger than {limit / (1024 * 1024)} MB.";

        using var request = Request(
            $"{_apiUrl}/repos/{repository}/zipball/{Uri.EscapeDataString(reference)}",
            token
        );
        using var response = await http.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                ct
            )
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            throw new GitHubException(
                $"GitHub did not give the sources of {reference} ({(int)response.StatusCode} {response.ReasonPhrase})."
            );

        if (response.Content.Headers.ContentLength > limit)
            throw new GitHubException(tooLarge);

        var buffer = new MemoryStream();
        var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);

        await using (stream.ConfigureAwait(false))
        {
            var chunk = new byte[81920];
            int read;

            while ((read = await stream.ReadAsync(chunk, ct).ConfigureAwait(false)) > 0)
            {
                if (buffer.Length + read > limit)
                    throw new GitHubException(tooLarge);

                await buffer.WriteAsync(chunk.AsMemory(0, read), ct).ConfigureAwait(false);
            }
        }

        buffer.Position = 0;

        return buffer;
    }

    /// <summary>
    /// What GitHub answers for <paramref name="path"/>; <paramref name="what"/> is what was asked
    /// for ("release", "branch main") and <paramref name="named"/> whether that is one thing by
    /// name, for the refusal.
    /// </summary>
    private async Task<JsonDocument> GetAsync(
        string path,
        string repository,
        string what,
        bool named,
        string? token,
        CancellationToken ct
    )
    {
        using var request = Request(_apiUrl + path, token);
        using var response = await http.SendAsync(request, ct).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            throw new GitHubException(
                Refusal(response, repository, what, named, token is not null)
            );

        return JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false)
        );
    }

    private static HttpRequestMessage Request(string url, string? token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);

        request.Headers.UserAgent.ParseAdd(USER_AGENT);
        request.Headers.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/vnd.github+json")
        );
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");

        if (!string.IsNullOrEmpty(token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return request;
    }

    private static string Refusal(
        HttpResponseMessage response,
        string repository,
        string what,
        bool named,
        bool hasToken
    ) =>
        response.StatusCode switch
        {
            HttpStatusCode.NotFound when named => $"{repository} has no {what}.",
            HttpStatusCode.NotFound => hasToken
                ? $"{repository} has no {what}, or the token can't see it."
                : $"{repository} has no {what}, or it is private: add a token that can read it.",
            HttpStatusCode.Unauthorized => "GitHub refused the token: it is wrong or expired.",
            HttpStatusCode.Forbidden
            or HttpStatusCode.TooManyRequests
                when response.Headers.TryGetValues("x-ratelimit-remaining", out var left)
                    && left.FirstOrDefault() == "0" =>
                "GitHub's rate limit is used up; the next check tries again. A token raises the limit.",
            HttpStatusCode.Forbidden => "GitHub refused: the token can't read the repository.",
            _ => $"GitHub answered {(int)response.StatusCode} {response.ReasonPhrase}.",
        };

    [GeneratedRegex(@"^(https?://)?(www\.)?github\.com/", RegexOptions.IgnoreCase)]
    private static partial Regex RepositoryPrefix();

    [GeneratedRegex(@"^[A-Za-z0-9_.-]{1,100}$")]
    private static partial Regex NamePattern();
}

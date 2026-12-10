using System;

namespace Turbo.Runtime.GitHub;

/// <summary>The commit a branch on GitHub is at: its hash names the sources it is.</summary>
public sealed record GitHubCommit(string Sha, string HtmlUrl, DateTime? CommittedAtUtc);

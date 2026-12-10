using System;

namespace Turbo.Runtime.GitHub;

/// <summary>A release on GitHub: its tag names the sources it is.</summary>
public sealed record GitHubRelease(string Tag, string HtmlUrl, DateTime? PublishedAtUtc);

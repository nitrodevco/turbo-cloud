using System;

namespace Turbo.Runtime.GitHub;

/// <summary>Why GitHub did not give what was asked, in words for the panel.</summary>
public sealed class GitHubException(string message) : Exception(message);

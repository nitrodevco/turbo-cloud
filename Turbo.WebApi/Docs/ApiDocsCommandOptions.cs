namespace Turbo.WebApi.Docs;

/// <summary>What <c>Turbo.Main api-docs</c> was asked, and what is left over for the host's configuration.</summary>
public sealed record ApiDocsCommandOptions(
    string? OutPath,
    bool Help,
    string? Error,
    string[] HostArgs
);

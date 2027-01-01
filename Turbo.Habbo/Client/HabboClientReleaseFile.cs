namespace Turbo.Habbo.Client;

/// <summary>A file of a client release as its <c>release-manifest.json</c> lists it, its hash in lower case.</summary>
public sealed record HabboClientReleaseFile(string Path, long Size, string Sha256);

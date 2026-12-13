namespace Turbo.WebApi.Docs;

/// <summary>A key a caller sends in a header to be let in to a documented route (<see cref="ApiDoc.Keys"/>).</summary>
/// <param name="Name">The key's name in the document: <c>WiredReadKey</c>.</param>
/// <param name="Header">The header it is sent in.</param>
/// <param name="Description">What the key lets its holder do, and where it comes from.</param>
public sealed record ApiDocKey(string Name, string Header, string Description);

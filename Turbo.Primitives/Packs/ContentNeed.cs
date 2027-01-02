namespace Turbo.Primitives.Packs;

/// <summary>
/// A permission node that installing a pack needs, and the title of the content section that
/// needs it (<see cref="IContentSection.InstallNodesOf"/>).
/// </summary>
public sealed record ContentNeed(string Title, string Node);

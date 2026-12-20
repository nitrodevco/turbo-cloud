namespace Turbo.Primitives.Plugins.Content;

/// <summary>
/// A content section the server knows, for whoever checks who may install or export it.
/// <see cref="Listed"/> is whether its rows are listed to choose from for a new plugin, or named
/// one by one by their id (<see cref="IContentSection.Listed"/>).
/// </summary>
public sealed record ContentSectionInfo(
    string Name,
    string Title,
    string InstallNode,
    string ExportNode,
    bool Listed
);

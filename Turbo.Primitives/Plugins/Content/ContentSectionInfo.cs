namespace Turbo.Primitives.Plugins.Content;

/// <summary>A content section the server knows, for whoever checks who may install or export it.</summary>
public sealed record ContentSectionInfo(
    string Name,
    string Title,
    string InstallNode,
    string ExportNode
);

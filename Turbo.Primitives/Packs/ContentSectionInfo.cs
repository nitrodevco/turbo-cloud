using System.Collections.Immutable;

namespace Turbo.Primitives.Packs;

/// <summary>
/// A content section the server knows, for whoever checks who may install or export it.
/// <see cref="InstallNodes"/> are all an install of it may need; what one pack needs of them is in
/// its <see cref="PackContents.Needs"/>.
/// <see cref="Listed"/> is whether its rows are listed to choose from for a new pack, or named
/// one by one by their id (<see cref="IContentSection.Listed"/>).
/// </summary>
public sealed record ContentSectionInfo(
    string Name,
    string Title,
    ImmutableArray<string> InstallNodes,
    string ExportNode,
    bool Listed
);

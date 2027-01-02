using System.Collections.Generic;
using Turbo.Admin.Assets;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;

namespace Turbo.Admin.Content.Sections;

/// <summary>
/// The client's sounds as pack content: its trax samples, each a file
/// <c>content/sounds/sound_machine_sample_&lt;number&gt;.mp3</c>, the name the client asks for.
/// </summary>
internal sealed class SoundContentSection(AssetFiles files, IAssetBundleStore store)
    : AssetFileContentSection(files, store)
{
    public const string NAME = "sounds";

    public override string Name => NAME;

    public override string Title => "Sounds";

    public override int Order => 38;

    protected override IReadOnlyList<AssetBundleKind> Kinds => [AssetBundleKind.Sound];

    protected override (AssetBundleKind Kind, string Name) OwnerOf(string path) =>
        (AssetBundleKind.Sound, path);
}

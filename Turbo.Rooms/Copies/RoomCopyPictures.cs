using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.StuffData;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Players;

namespace Turbo.Rooms.Copies;

/// <summary>
/// The pictures a copy's background and billboards show, which name them by full address, on a
/// host that is not this hotel's: each is taken into the hotel's own image library and its furni
/// pointed there. One that can't be had keeps the address it came with.
/// </summary>
internal sealed class RoomCopyPictures(IImageLibraryCopies library)
{
    /// <summary>The folder under the image library they are kept in, as Arcturus names the furni.</summary>
    public const string FOLDER = "ads_bg";

    /// <summary>Says what <see cref="CopyAsync"/> would do; nothing is downloaded.</summary>
    public async Task PlanAsync(RoomCopyDraft draft, CancellationToken ct) =>
        await FindAsync(draft, ct).ConfigureAwait(false);

    /// <summary>Copies the pictures and points the draft's furni at the copies.</summary>
    public async Task CopyAsync(RoomCopyDraft draft, PlayerId player, CancellationToken ct)
    {
        if (await FindAsync(draft, ct).ConfigureAwait(false) is not { } found)
            return;

        var (address, pictures) = found;
        var copies = await library
            .CopyAsync(FOLDER, [.. pictures.Keys], player, ct)
            .ConfigureAwait(false);

        foreach (var (picture, path) in copies)
        foreach (var map in pictures[picture])
            map[RoomBrandingFurniture.IMAGE_URL] = address + path;

        draft.Notes.Add(
            "Background and billboard pictures that could not be downloaded keep the address they had",
            pictures.Count - copies.Count
        );
    }

    /// <summary>
    /// The pictures to copy, each with the map data of every furni that shows it, and the address of
    /// the library they go to; null when there are none or the hotel has no library of its own.
    /// </summary>
    private async Task<(string Address, Dictionary<string, List<JsonObject>> Pictures)?> FindAsync(
        RoomCopyDraft draft,
        CancellationToken ct
    )
    {
        var pictures = new Dictionary<string, List<JsonObject>>(StringComparer.Ordinal);

        foreach (
            var furni in draft.Furni.Where(x =>
                x.Definition.LogicName == RoomBrandingFurniture.LOGIC_NAME
            )
        )
        {
            if (
                furni.Sections[ExtraDataSectionType.STUFF] is not JsonObject stuff
                || stuff[nameof(IMapStuffData.Data)] is not JsonObject map
                || map[RoomBrandingFurniture.IMAGE_URL]?.GetValue<string>() is not { } picture
                || string.IsNullOrWhiteSpace(picture)
            )
                continue;

            // One picture however its address is written: the client asks for it over https.
            var asked = HttpsAddress.Of(picture) ?? picture;

            if (!pictures.TryGetValue(asked, out var maps))
                pictures[asked] = maps = [];

            maps.Add(map);
        }

        if (pictures.Count == 0)
            return null;

        if (await library.GetAddressAsync(ct).ConfigureAwait(false) is not { } address)
        {
            draft.Notes.Add(
                "Background and billboard pictures stay on the host they are on: this hotel has no https address for pictures of its own",
                pictures.Count
            );

            return null;
        }

        // A room exported here and built again shows the hotel's own already.
        foreach (
            var own in pictures.Keys.Where(x =>
                x.StartsWith(address, StringComparison.OrdinalIgnoreCase)
            )
        )
            pictures.Remove(own);

        if (pictures.Count == 0)
            return null;

        draft.Notes.Add(
            "Background and billboard pictures are copied to this hotel's own, and show once its assets are published",
            pictures.Count
        );

        return (address, pictures);
    }
}

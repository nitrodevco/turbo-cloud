using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// The football gate (<c>fball_gate</c>, the one furni of the client's
/// <c>furniture_clothing_change</c>): it holds one kit per gender. Whoever may edit furniture
/// here dresses it from the avatar editor, one gender at a time
/// (<see cref="SetClothingChangeInteraction"/>); the kits live in the legacy data the client
/// reads (<see cref="ClothingChangeData"/>).
/// A player who walks into it puts the kit's clothes on over their own look, head and hair left
/// as they are, and one who already wears a kit takes it off. The parts swapped are the furni
/// data's <c>customparams</c> ("ca-cc-ch-lg-sh-wa"). The kit is worn in this room only
/// (<c>RoomAvatarModule.DressPlayerInRoom</c>) and never saved, so leaving the room or
/// disconnecting ends it; Arcturus Morningstar saves the kit and puts the old look back on
/// those events, which leaves a player in the kit when it misses one. Saving a look in the
/// avatar editor takes the kit off, as there. Inference: no official capture of a gate.
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurnitureClothingChangeLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureFloorLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "clothing_change";
    public const string CLASSNAME = "fball_gate";

    /// <summary>The set types a kit swaps when the furni data names none.</summary>
    private static readonly string[] KIT_SET_TYPES = ["ca", "cc", "ch", "lg", "sh", "wa"];

    private const char SET_TYPE_SEPARATOR = '-';

    // Its data is the two looks, never a state, whatever states the furni has: an undressed booth
    // sends empty looks, so the client dresses it in its default (FurnitureClothingChangeLogic +
    // FurnitureClothingChangeWidgetHandler: only an empty look is defaulted, "0" would be a look).
    protected override bool _emptyUntilStored => true;

    public override async Task OnWalkOnAsync(IRoomAvatarContext ctx, CancellationToken ct)
    {
        await base.OnWalkOnAsync(ctx, ct);

        if (ctx.RoomObject is not IRoomPlayer player)
            return;

        if (AvatarModule.DressPlayerInRoom(player.PlayerId, null))
            return;

        var (boy, girl) = ClothingChangeData.Parse(GetLegacyString());
        var kit = player.Gender == AvatarGenderType.Female ? girl : boy;

        if (kit.Length == 0)
            return;

        var setTypes = _ctx.Definition.CustomParams?.Split(
            SET_TYPE_SEPARATOR,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
        );

        AvatarModule.DressPlayerInRoom(
            player.PlayerId,
            FigureString.WithPartsFrom(
                player.Figure,
                kit,
                setTypes is { Length: > 0 } ? setTypes : KIT_SET_TYPES
            )
        );
    }

    public override async Task<bool> OnInteractAsync(
        ActionContext ctx,
        FurnitureInteraction interaction,
        CancellationToken ct
    )
    {
        if (interaction is not SetClothingChangeInteraction dress)
            return false;

        if (!await HasRightsAsync(ctx))
            return Reject(ctx, interaction, "no rights");

        if (!IsFigure(dress.Figure))
            return Reject(ctx, interaction, "not a figure string");

        var (boy, girl) = ClothingChangeData.Parse(GetLegacyString());

        if (dress.Gender == AvatarGenderType.Female)
            girl = dress.Figure;
        else
            boy = dress.Figure;

        await SetLegacyDataAsync(ClothingChangeData.Compose(boy, girl));

        return true;
    }

    /// <summary>
    /// A figure is part codes joined by dots and dashes. Anything else, a comma above all,
    /// would break the two-look data apart, and the text goes out to everyone in the room.
    /// </summary>
    private bool IsFigure(string figure) =>
        figure.Length > 0
        && figure.Length <= RoomConfig.FigureMaxLength
        && figure.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-');
}

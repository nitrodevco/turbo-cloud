using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Variables;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Addons;

public abstract class FurnitureWiredAddonLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredLogic(stuffDataFactory, ctx), IWiredAddon
{
    public override WiredType WiredType => WiredType.Addon;

    /// <summary>
    /// An add-on keeps no text unless its editor has an input for one: the editor of a box
    /// without one writes an empty text (habbo-js
    /// <c>wired_setup/DefaultElement.readStringParamFromForm</c>), so whatever came in its place
    /// did not come from the editor. The add-ons with an input override this with its limit, or
    /// list their inputs in <see cref="FurnitureWiredLogic.GetTextFields"/>.
    /// </summary>
    protected override int GetStringParamMaxLength() => 0;

    /// <summary>
    /// The text of a placeholder add-on that can print several names or values: the name, and
    /// with "show all" a tab and the delimiter, <c>TextInputParam("", 5, ...)</c> (habbo-js
    /// <c>uibuilder/presets/sections/applications/PlaceholderTypeSection.js</c>). The name is
    /// held to what Habbo's server refuses past (<see cref="WiredNameRules.MAX_LENGTH"/>).
    /// </summary>
    protected static IReadOnlyList<WiredTextField> PlaceholderTextFields { get; } =
    [new WiredTextField(WiredNameRules.MAX_LENGTH), new WiredTextField(5)];

    /// <summary>
    /// The variable box sharing this tile, if any. Addons that extend a variable (sub-variables,
    /// fx) belong to the box they stand on.
    /// </summary>
    protected FurnitureWiredVariableLogic? GetVariableBoxOnTile() =>
        GetLogicOnTile<FurnitureWiredVariableLogic>();

    /// <summary>
    /// The first furni of this kind sharing the addon's tile, else the first of the add-ons a
    /// "From Another Room" on the tile imports, if any.
    /// </summary>
    protected TLogic? GetLogicOnTile<TLogic>()
        where TLogic : class
    {
        WiredVariableReference? reference = null;

        foreach (var item in FurniModule.GetFloorItemsOnTile(_ctx.GetTileIdx()))
        {
            if (item.Logic is TLogic logic)
                return logic;

            reference ??= item.Logic as WiredVariableReference;
        }

        return reference?.ImportedAddons.OfType<TLogic>().FirstOrDefault();
    }

    /// <summary>
    /// An add-on flashes with its stack's conditions each time the stack passes, and not when
    /// they fail, whether or not an effect then runs (official client capture, golden replay
    /// fixture of the W1-W8 labs 2026-10-24/25: Username 267/267 and Variable Placeholder 76/76
    /// with the stack passing, 0/5 failing; Furni Name 150/150, Execute In Order 21/21, Movement
    /// Physics 12/12, Animation Time 12/12, the filters 56/56, Chest Item Type Scanner 23/23,
    /// Random 10/10, two of them on a stack without an effect, wired matrix addon.1.R3 and
    /// addon.18.R3). The few that never flash say so.
    /// </summary>
    public virtual bool FlashesWithStack => true;

    public virtual Task<bool> MutatePolicyAsync(
        IWiredProcessingContext ctx,
        CancellationToken ct
    ) => Task.FromResult(true);

    /// <summary>
    /// Records that this kind of add-on changed the firing. False when a lower box of the same
    /// kind already did: Habbo combines two of a kind instead of letting the upper replace the
    /// lower (official client capture 2026-10-24, W1 lab: two Animation Times add up, addon.9.R2
    /// 175 + 2000 = 2175; two Movement Physics add up, addon.7.R2/R3 7/7; two Projectiles keep
    /// the lower box, addon.21.R2).
    /// </summary>
    protected bool IsFirstOfKind(IWiredProcessingContext ctx) =>
        ctx.Policy.AppliedAddons.Add(WiredCode);

    public virtual Task BeforeEffectsAsync(IWiredProcessingContext ctx, CancellationToken ct) =>
        Task.CompletedTask;

    public virtual Task AfterEffectsAsync(IWiredProcessingContext ctx, CancellationToken ct) =>
        Task.CompletedTask;
}

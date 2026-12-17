using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.WiredUi;

/// <summary>"Wired Cutscene Choices UI": up to twenty choices, one of them picked.</summary>
[RoomObjectLogic("wf_ui_cutscene_options")]
public class FurnitureWiredUiCutsceneLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredUiLogic(stuffDataFactory, ctx)
{
    public override WiredUiType UiType => WiredUiType.Cutscene;
}

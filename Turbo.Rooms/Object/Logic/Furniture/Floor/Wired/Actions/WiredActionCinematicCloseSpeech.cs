using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>"Close Cinematic Speech": closes these speakers' cards for the affected users.</summary>
[RoomObjectLogic("wf_act_cine_close_speech")]
public class WiredActionCinematicCloseSpeech(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredCinematicActionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredActionType.CINEMATIC_CLOSE_SPEECH;

    protected override bool AllowsWallFurni => true;

    public override List<IWiredParamRule> GetIntParamRules() => [new WiredBoolParamRule(true)];

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() =>
        [WiredSources.Users, WiredSources.Users];

    public override async Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        var speakers = GetSubjects(ctx, GetIntParamOrDefault(0, true));
        var closed = false;

        foreach (var viewer in GetViewers(ctx))
        foreach (var speaker in speakers)
            closed |= await CinematicSystem.CloseSpeechAsync(viewer, speaker, ct);

        return closed;
    }
}

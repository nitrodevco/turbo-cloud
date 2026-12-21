using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// "Control User Camera" (habbo-js 140 <c>UnknownDefaultActionType_9620d3</c>). Its ten ints go to
/// the client as they are: walking, chat bar (only while room speech stays visible), zoom, the
/// initial zoom level and its duration, furni use, skip, room speech, clicking users, clicking
/// furni. The client does nothing with furni use, so the room alone refuses it; walking, talking
/// and the clicks the room refuses as well.
/// </summary>
[RoomObjectLogic("wf_act_cine_control_camera")]
public class WiredActionCinematicControlCamera(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredCinematicActionLogic(stuffDataFactory, ctx)
{
    private const int PARAM_WALK = 0;
    private const int PARAM_CHAT = 1;
    private const int PARAM_ZOOM = 2;
    private const int PARAM_INITIAL_ZOOM = 3;
    private const int PARAM_ZOOM_DURATION = 4;
    private const int PARAM_USE_FURNI = 5;
    private const int PARAM_SKIP = 6;
    private const int PARAM_KEEP_SPEECH = 7;
    private const int PARAM_CLICK_USERS = 8;
    private const int PARAM_CLICK_FURNI = 9;

    public override int WiredCode => (int)WiredActionType.CINEMATIC_CONTROL_CAMERA;

    // Between "Stop Camera Control" and the effects that need the control it gives: by their
    // codes a stack with both would run it after them, and they would do nothing (inference).
    public override int RunOrder => (int)WiredActionType.CINEMATIC_STOP_CAMERA * 10 + 1;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            new WiredBoolParamRule(false),
            new WiredBoolParamRule(false),
            new WiredBoolParamRule(false),
            new WiredRangeParamRule(MIN_ZOOM, MAX_ZOOM, DEFAULT_ZOOM),
            new WiredRangeParamRule(0, MAX_ZOOM_DURATION_MS, DEFAULT_ZOOM_DURATION_MS),
            new WiredBoolParamRule(false),
            // A fresh box lets the user skip (official client capture 2026-12-21).
            new WiredBoolParamRule(true),
            new WiredBoolParamRule(false),
            new WiredBoolParamRule(false),
            new WiredBoolParamRule(false),
        ];

    public override async Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        var viewers = GetViewers(ctx);
        var keepsSpeech = IsOn(PARAM_KEEP_SPEECH);
        var freedoms =
            (keepsSpeech ? When(PARAM_CHAT, WiredCameraFreedoms.Chat) : WiredCameraFreedoms.None)
            | When(PARAM_WALK, WiredCameraFreedoms.Walk)
            | When(PARAM_USE_FURNI, WiredCameraFreedoms.UseFurni)
            | When(PARAM_SKIP, WiredCameraFreedoms.Skip)
            | When(PARAM_CLICK_USERS, WiredCameraFreedoms.ClickUsers)
            | When(PARAM_CLICK_FURNI, WiredCameraFreedoms.ClickFurni);

        foreach (var viewer in viewers)
            await CinematicSystem.ControlAsync(
                viewer,
                freedoms,
                [
                    Flag(PARAM_WALK),
                    keepsSpeech ? Flag(PARAM_CHAT) : 0,
                    Flag(PARAM_ZOOM),
                    GetIntParamOrDefault(PARAM_INITIAL_ZOOM, DEFAULT_ZOOM),
                    GetIntParamOrDefault(PARAM_ZOOM_DURATION, DEFAULT_ZOOM_DURATION_MS),
                    Flag(PARAM_USE_FURNI),
                    Flag(PARAM_SKIP),
                    Flag(PARAM_KEEP_SPEECH),
                    Flag(PARAM_CLICK_USERS),
                    Flag(PARAM_CLICK_FURNI),
                ],
                ct
            );

        return viewers.Count > 0;
    }

    private bool IsOn(int param) => GetIntParamOrDefault(param, false);

    private int Flag(int param) => IsOn(param) ? 1 : 0;

    private WiredCameraFreedoms When(int param, WiredCameraFreedoms freedom) =>
        IsOn(param) ? freedom : WiredCameraFreedoms.None;
}

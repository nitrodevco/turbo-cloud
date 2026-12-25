using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.RoomItem;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

public abstract class FurnitureWiredActionLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredLogic(stuffDataFactory, ctx), IWiredAction
{
    public override WiredType WiredType => WiredType.Action;

    private long _delayMs = 0;

    public override List<Type> GetDefinitionSpecificTypes() =>
        [.. base.GetDefinitionSpecificTypes(), typeof(int)];

    public long GetDelayMs() => _delayMs;

    public virtual bool IsNegative => false;

    /// <summary>
    /// None: an effect's editor with no text input writes an empty text (habbo-js
    /// <c>wired_setup/DefaultElement.readStringParamFromForm</c>), so whatever came in its place
    /// did not come from the editor. The effects with an input override this with its limit.
    /// </summary>
    protected override int GetStringParamMaxLength() => 0;

    /// <summary>
    /// The message text area Show Message and the two bot talk boxes share,
    /// <c>TextAreaParam(40, -1, 8, -1, 400)</c>:
    /// <see cref="Configuration.WiredConfig.ShowMessageMaxLength"/> characters on at most 8 lines
    /// (habbo-js <c>actiontypes/Chat.js</c>, <c>BotTalk.js</c>, <c>BotTalkDirectToAvatar.js</c>).
    /// </summary>
    protected WiredTextField ChatMessageField => new(WiredConfig.ShowMessageMaxLength, 8);

    /// <summary>
    /// Effects of different types run in one fixed order, whatever their stacking or ids: Give
    /// Variable before Change Variable (18/18) and Remove Variable (8/8), Toggle State before Match
    /// Snapshot (14/14), Freeze before Unfreeze (4/4), while same-type effects run in a random
    /// order (official client capture 2026-10-25, LAB-W5 wlab9 S67, LAB-W2 S55, LAB-W3 S51; LAB-W4
    /// action.49.L4). Every measured pair follows the box codes but Show Message's (see there);
    /// that the codes order the unmeasured pairs too is an inference.
    /// </summary>
    public virtual int RunOrder => WiredCode * 10;

    public virtual Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct) =>
        Task.FromResult(true);

    /// <summary>
    /// A furni this action moves ran into a user: what the "furni collides with user" trigger
    /// listens for. A bot is a user here and triggers it: blocked by the bot Frank it fired with
    /// Frank as the triggerer (official client capture 2026-10-24, wired matrix trigger.11.R2,
    /// 3/3). Queued, so the action does not wait for whatever the trigger sets off.
    /// </summary>
    protected void PublishCollision(IRoomFloorItem item, IRoomAvatar avatar) =>
        _ctx.PublishRoomEventAsync(
                new RoomItemCollisionEvent
                {
                    RoomId = _roomGrain.RoomId,
                    CausedBy = avatar is IRoomPlayer player
                        ? ActionContext.CreateForPlayer(player.PlayerId, _roomGrain.RoomId)
                        : ActionContext.CreateForBot(_roomGrain.RoomId),
                    ObjectId = item.ObjectId,
                    AvatarObjectId = avatar.ObjectId,
                },
                CancellationToken.None
            )
            .LogAndForget(Logger, "publish an event in room {RoomId}", _roomGrain.RoomId);

    /// <summary>The first avatar cycle after <paramref name="atMs"/>, on the room's cycle grid.</summary>
    protected long AvatarCycleAfter(long atMs)
    {
        var tickMs = RoomConfig.AvatarTickMs;
        var intoCycle = ((atMs - AvatarTickSystem.NextCycleAtMs) % tickMs + tickMs) % tickMs;

        return atMs - intoCycle + tickMs;
    }

    /// <summary>Runs <paramref name="work"/> on the wired clock at the room's next avatar cycle.</summary>
    protected void RunAtNextAvatarCycle(Func<CancellationToken, Task> work)
    {
        var now = WiredSystem.DeferredNowMs;

        WiredSystem.RunAfter((int)(AvatarCycleAfter(now) - now), work);
    }

    /// <summary>
    /// What comes on when a teleport's effect goes: that of the area the avatar landed on, which
    /// waited for it, else the one it kept (official client capture 2026-12-24, Teleport To: 193
    /// from the trampoline landed on 3.3 s after the 4 went on, not on landing; 233 again for one
    /// who wore it before; 1/1 each).
    /// </summary>
    protected Task EndTeleportEffectAsync(IRoomAvatar avatar, CancellationToken ct) =>
        MapModule.TryGetHighestFloorItem(MapModule.TileOf(avatar), out var item)
        && item.Logic is FurnitureEffectAreaLogic area
        && area.HasEffectFor(avatar)
            ? area.PutEffectOnAsync(avatar, ct)
            : AvatarModule.PutKeptEffectBackAsync(avatar, ct);

    /// <summary>Whether <paramref name="avatar"/> is still the one in the room under its id.</summary>
    protected bool IsInRoom(IRoomAvatar avatar) =>
        AvatarModule.TryGetAvatar(avatar.ObjectId, out var current) && current == avatar;

    /// <summary>
    /// Shows a wired effect on the avatars, <paramref name="getEffectId"/> asked for each. It goes
    /// on at the next avatar cycle, not as the box runs, and a pet shows none (official client
    /// capture 2026-12-23: a bot took it, a pet did not).
    /// </summary>
    protected void GiveWiredEffect(List<IRoomAvatar> avatars, Func<int> getEffectId) =>
        RunAtNextAvatarCycle(async token =>
        {
            foreach (var avatar in avatars)
            {
                if (avatar is not IRoomPet && IsInRoom(avatar))
                    await AvatarModule.SetAvatarWiredEffectAsync(
                        avatar.ObjectId,
                        getEffectId(),
                        token
                    );
            }
        });

    protected override async Task FillInternalDataAsync(CancellationToken ct)
    {
        await base.FillInternalDataAsync(ct);

        _delayMs = WiredPulses.ActionDelayToMs(
            _wiredData.GetDefinitionParam<int>(0),
            WiredConfig.ActionDelayMaxPulses
        );
    }
}

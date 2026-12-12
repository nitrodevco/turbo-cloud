using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

/// <summary>
/// The hockey scoreboard (<c>hockey_score</c>): a board counted by hand, and no part of any game
/// or team. Its state is the score it shows, 0 to 99, or <see cref="OFF_STATE"/> when it is off
/// (the furni's own states: 0 to 99 and -1). The client's clicks
/// (<c>FurnitureHockeyScoreLogic.as</c>, WIN63-202407091256): the sprite tagged <c>inc</c> sends
/// 2, <c>dec</c> sends 1, and a double click on <c>off</c> or a use sends 3, which turns it on
/// or off. Turned on, it shows 0.
/// Every one of them is done from a tile beside it: from further away the avatar walks there
/// first, as to a floor switch, and walking off elsewhere on the way drops the click.
/// Like a football scoreboard it goes round: past 99 it shows 0, and below 0 it shows 99.
/// Inference: a board that is off counts nothing.
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurnitureHockeyScoreLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWalkToUseLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "hockey_score";
    public const string CLASSNAME = "hockey_score";

    public const int OFF_STATE = -1;
    public const int MAX_SCORE = 99;

    private const int USE_DECREASE = 1;
    private const int USE_INCREASE = 2;

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Everybody;

    public override bool CanToggle() => false;

    protected override int WalkTimeoutMs => RoomConfig.HockeyScoreWalkTimeoutMs;

    public override Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct)
    {
        if (GetAvatar(ctx) is not { } avatar)
            return Task.CompletedTask;

        return WalkToAsync(
            avatar,
            StandsBeside(avatar) ? [MapModule.ToIdx(avatar.X, avatar.Y)] : TilesBeside(avatar),
            (_, _) => ClickAsync(param),
            ct
        );
    }

    /// <summary>A use with nothing said of what was clicked turns it on or off.</summary>
    protected override Task UseFromTileAsync(
        ActionContext ctx,
        IRoomAvatar avatar,
        CancellationToken ct
    ) => ClickAsync(0);

    private Task ClickAsync(int param)
    {
        var state = GetState();
        var isOff = state == OFF_STATE;

        var next = param switch
        {
            USE_INCREASE => isOff ? state
            : state == MAX_SCORE ? 0
            : state + 1,
            USE_DECREASE => isOff ? state
            : state == 0 ? MAX_SCORE
            : state - 1,
            _ => isOff ? 0 : OFF_STATE,
        };

        return next == state ? Task.CompletedTask : SetStateAsync(next);
    }
}

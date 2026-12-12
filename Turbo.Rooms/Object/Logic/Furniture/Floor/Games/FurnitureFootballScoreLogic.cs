using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

/// <summary>
/// A football scoreboard (<c>fball_score_r</c>, <c>_g</c>, <c>_b</c>, <c>_y</c>; its furni data's
/// <c>customparams</c> "team,99"). It is a counter of its own, 0 to 99, and no part of the room's
/// game: a ball in a goal of its colour adds 1, no game counter starts or resets it, and it is
/// put back by hand (checked on Habbo by hand 2026-12-11, <c>docs/room-games.md</c>).
/// The client's clicks (<c>FurnitureHockeyScoreLogic.as</c>, WIN63-202407091256): the sprite
/// tagged <c>inc</c> sends 2, <c>dec</c> sends 1, and a double click on <c>off</c> or a use
/// sends 3. Arcturus Morningstar reads 1 as add and 2 as take away, the other way round from the
/// client's own names; the client's are followed.
/// Inference, as in Arcturus: anyone may click it, and it goes round past 99 and below 0.
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurnitureFootballScoreLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureFloorLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "football_score";

    public const int MAX_SCORE = 99;

    private const int USE_DECREASE = 1;
    private const int USE_INCREASE = 2;

    public GameTeamType Team =>
        GameFurniture.TryParseFootballScore(_ctx.Definition.Name, out var team)
            ? team
            : GameTeamType.None;

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Everybody;

    public override bool CanToggle() => false;

    public override Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct) =>
        param switch
        {
            USE_INCREASE => ShowAsync(GetState() + 1),
            USE_DECREASE => ShowAsync(GetState() - 1),
            _ => ShowAsync(0),
        };

    /// <summary>A ball went into a goal of this board's colour.</summary>
    public Task AddGoalAsync() => ShowAsync(GetState() + 1);

    private Task ShowAsync(int score) =>
        SetStateAsync(
            score > MAX_SCORE ? 0
            : score < 0 ? MAX_SCORE
            : score
        );
}

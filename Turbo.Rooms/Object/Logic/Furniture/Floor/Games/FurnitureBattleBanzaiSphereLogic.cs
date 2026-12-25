using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

/// <summary>
/// The Banzai sphere (<c>bb_apparatus</c> and its rare ones): it shows the room's game
/// (official client captures 2026-12-25, qlab-ctx45 to ctx47).
/// <list type="bullet">
/// <item>1 from a game's start, 3 while the counter that owns it holds it, and 2 once a held game
/// goes on.</item>
/// <item>10 to 13 once a team leads: red, green, blue, yellow. A tie shows the team that reached
/// the score first, and a held game goes on with its leader. Freeze's starting points leave it
/// at 1.</item>
/// <item>20 to 23 for the team that led when the game ended, however it ended, or 0 when nobody
/// scored, until the next start. One placed in between shows it too.</item>
/// <item>It changes at once, not on the beat as the other game furni do.</item>
/// </list>
/// Not kept: at a start Habbo also sends what it passes through as the teams' scores go back to 0
/// one by one (22, 0 and 1 in one moment). Inference: one placed during a game shows that game.
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurnitureBattleBanzaiSphereLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureFloorLogic(stuffDataFactory, ctx), IRoomGameFurni
{
    public const string LOGIC_NAME = "battlebanzai_sphere";

    private const int IDLE_STATE = 0;
    private const int GAME_STATE = 1;
    private const int RESUMED_STATE = 2;
    private const int HELD_STATE = 3;
    private const int LEADER_STATE = 10;
    private const int WINNER_STATE = 20;

    protected override StuffPersistanceType _stuffPersistanceType =>
        StuffPersistanceType.RoomActive;

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Nobody;

    /// <summary>
    /// Wired cannot change it: neither Toggle Furni State nor a write to <c>@state</c> did
    /// (official client capture 2026-12-25, qlab-ctx35).
    /// </summary>
    public override bool CanChangeState() => false;

    public override Task OnAttachAsync(CancellationToken ct)
    {
        StuffData.SetState(StateNow(IDLE_STATE).ToString());

        return base.OnAttachAsync(ct);
    }

    public async Task<bool> OnGameChangedAsync(RoomGameChange change, CancellationToken ct)
    {
        var current = GetState();
        var state = change switch
        {
            RoomGameChange.Started => GAME_STATE,
            RoomGameChange.Held => StateNow(RESUMED_STATE),
            RoomGameChange.Ended or RoomGameChange.Score => StateNow(current),
            _ => current,
        };

        if (current != state)
            await SetStateAsync(state);

        // Sent already, so not with the game furni that wait for the beat.
        return false;
    }

    private int StateNow(int current)
    {
        var leader = GameSystem.LeadingTeam;

        if (!GameSystem.IsGameRunning)
            return leader == GameTeamType.None ? IDLE_STATE : StateOf(WINNER_STATE, leader);

        if (GameSystem.IsGamePaused)
            return HELD_STATE;

        if (leader != GameTeamType.None)
            return StateOf(LEADER_STATE, leader);

        return current == RESUMED_STATE ? RESUMED_STATE : GAME_STATE;
    }

    private static int StateOf(int first, GameTeamType team) => first + team - GameTeamType.Red;
}

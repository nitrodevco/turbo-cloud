using System.Collections.Generic;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.StuffData;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// The Vote Counter (<c>vote_count_add</c>, "Sums up all number signs in the room"; the client's
/// <c>furniture_vote_counter</c>). A use by someone with rights, or wired, starts a count from
/// zero (<see cref="VoteCounterStates.COUNTING"/>, its lamp green), and the next ends it. While it
/// counts, the first number sign each user and bot in the room holds up is added to the total it
/// shows; a picture sign is no vote. Its state and total are its stuff data
/// (<see cref="IVoteStuffData"/>) and stay with it; who has voted is the room's memory only, so a
/// count left open while its room unloads takes a vote from each of them again.
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurnitureVoteCounterLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureFloorLogic(stuffDataFactory, ctx)
{
    /// <summary>The client's name for its logic, which the gamedata import gives a new definition of it.</summary>
    public const string LOGIC_NAME = "vote_counter";

    protected override StuffDataType _stuffDataType => StuffDataType.VoteKey;

    // Whoever voted in this count. A player who leaves and comes back is another avatar and the
    // same voter, so they are known by who they are and not by their place in the room.
    private readonly HashSet<(RoomObjectType Type, int Id)> _voters = [];

    public override Task SetStateAsync(int state, bool refresh = true)
    {
        if (
            state == VoteCounterStates.COUNTING
            && GetState() != VoteCounterStates.COUNTING
            && StuffData is IVoteStuffData votes
        )
        {
            _voters.Clear();
            votes.SetResult(0);
        }

        return base.SetStateAsync(state, refresh);
    }

    /// <summary>An avatar in the room holds up a sign.</summary>
    internal void CountSign(IRoomAvatar avatar, int sign)
    {
        if (
            GetState() != VoteCounterStates.COUNTING
            || sign is < 0 or > VoteCounterStates.HIGHEST_NUMBER_SIGN
            || StuffData is not IVoteStuffData votes
            || VoterOf(avatar) is not { } voter
            || !_voters.Add(voter)
        )
            return;

        votes.SetResult(votes.Result + sign);

        PersistStuffData(refresh: true);
    }

    private static (RoomObjectType, int)? VoterOf(IRoomAvatar avatar) =>
        avatar switch
        {
            IRoomPlayer player => (RoomObjectType.Player, player.PlayerId.Value),
            IRoomBot bot => (RoomObjectType.Bot, bot.BotId),
            _ => null,
        };
}

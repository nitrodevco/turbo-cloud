using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Rooms.Object.Avatars;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// A furni that decides avatar by avatar who may step onto it (the HC, costume and group gates). A
/// walk is planned through it like any open tile; the step onto it asks <see cref="Admits"/>, and
/// a walk it refuses stops in front of it and is told why, if the client has a way to say so
/// (<see cref="TurnAwayAsync"/>). The avatar tick asks this rather than naming the furni. Only
/// walking is asked: a teleport, a roller or wired that puts an avatar down on it does not.
/// </summary>
public interface IRoomPassageLogic
{
    /// <summary>Whether <paramref name="avatar"/> may step onto it now.</summary>
    public bool Admits(IRoomAvatar avatar);

    /// <summary><paramref name="avatar"/>'s walk was stopped in front of it.</summary>
    public Task TurnAwayAsync(IRoomAvatar avatar, CancellationToken ct);
}

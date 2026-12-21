using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;

namespace Turbo.Primitives.Rooms.Object.Logic.Furniture;

public interface IFurnitureFloorLogic : IFurnitureLogic
{
    new IRoomFloorItemContext Context { get; }
    public bool CanStack();
    public bool CanWalk();
    public bool CanSit();
    public bool CanLay();

    /// <summary>
    /// Whether this item may go on top of it, where anything may (<see cref="CanStack"/>): a
    /// roller takes nothing bigger than one tile and no other roller.
    /// </summary>
    public bool CanStackItem(IRoomFloorItem item);

    /// <summary>
    /// Whether it goes on the bare floor only, never on top of another furni, however it gets
    /// there: placed, moved by hand or moved by wired (a Battle Banzai or a Freeze tile).
    /// </summary>
    public bool StandsOnFloorOnly();

    /// <summary>
    /// Whether it decides its tiles' height whatever else stands there, its own top being the
    /// tile's (a stacking helper). Of several on a tile, the highest does.
    /// </summary>
    public bool SetsTileHeight();

    /// <summary>
    /// Whether a click on its tile is a click on it, which the "user clicks tile" trigger picks
    /// (an invisible click tile).
    /// </summary>
    public bool ListensForTileClicks();

    /// <summary>
    /// Whether this avatar stays lying down on it though it cannot be lain on (a pet in its
    /// breeding nest, also when the other parent steps in beside it).
    /// </summary>
    public bool KeepsLying(IRoomAvatar avatar);

    public Altitude GetPostureOffset();

    /// <summary>
    /// The number the client reads beside a floor furni's stuff data as its "extras": a song
    /// disk's song id. Zero for everything else.
    /// </summary>
    public int GetObjectExtra();
    public Task OnInvokeAsync(IRoomAvatar avatar, CancellationToken ct);
    public Task OnWalkOnAsync(IRoomAvatar avatar, CancellationToken ct);
    public Task OnWalkOffAsync(IRoomAvatar avatar, CancellationToken ct);
}

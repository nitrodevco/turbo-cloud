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

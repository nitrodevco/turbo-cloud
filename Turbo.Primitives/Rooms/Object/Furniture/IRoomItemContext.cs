using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Snapshots;

namespace Turbo.Primitives.Rooms.Object.Furniture;

public interface IRoomItemContext : IRoomObjectContext
{
    new IRoomItem RoomObject { get; }
    public FurnitureDefinitionSnapshot Definition { get; }
    public Task UpdateItemAsync();
    public Task RefreshStuffDataAsync();
}

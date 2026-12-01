using System.Collections.Generic;
using System.Linq;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Addons;

namespace Turbo.Rooms.Grains.Systems;

/// <summary>The room's Global Placeholder add-ons, whose tokens every wired text of the room reads.</summary>
public sealed partial class RoomWiredSystem
{
    // Every stack's Global Placeholder add-ons in stack order, listed when the stacks are rebuilt:
    // every text an effect formats reads them, and each read sorted the room's stacks to find them.
    private List<WiredAddonGlobalPlaceholder> _globalPlaceholders = [];

    /// <summary>The named Global Placeholder add-ons of every stack, in stack order.</summary>
    public IEnumerable<WiredAddonGlobalPlaceholder> GlobalPlaceholders =>
        _globalPlaceholders.Where(x => x.Token.Length > 0);

    private void ListGlobalPlaceholders() =>
        _globalPlaceholders = [
            .. _stacksById
                .OrderBy(x => x.Key)
                .SelectMany(x => x.Value.Addons.OfType<WiredAddonGlobalPlaceholder>()),
        ];
}

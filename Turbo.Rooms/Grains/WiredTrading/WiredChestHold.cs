using System.Collections.Generic;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Rooms.Grains.WiredTrading;

/// <summary>What a chest keeps for one player's open contract trade; nothing else wired gives takes it.</summary>
internal sealed class WiredChestHold
{
    public required HashSet<RoomObjectId> ItemIds { get; init; }

    public required int Coins { get; set; }
}

using System.Collections.Generic;

namespace Turbo.Primitives.Rooms.Copies;

/// <summary>What a wired contract furni asks and gives. The numbers are the client's.</summary>
public sealed record RoomCopyContract
{
    public int Type { get; init; }

    /// <summary>The alternatives a user may give, or null for a contract that asks nothing.</summary>
    public IReadOnlyList<IReadOnlyList<RoomCopyContractNode>>? Give { get; init; }

    /// <summary>What they get for it, or null for a contract that gives nothing.</summary>
    public IReadOnlyList<RoomCopyContractNode>? Get { get; init; }

    public int PaymentMode { get; init; }
    public string? ReceiveText { get; init; }
    public string? LayoutType { get; init; }
    public int RewardCategory { get; init; }
    public bool ShowDialog { get; init; }
    public string? RewardText { get; init; }
}

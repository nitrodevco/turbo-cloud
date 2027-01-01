using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Turbo.Primitives.Inventory.Snapshots;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.WiredTrading;
using Turbo.Primitives.WiredTrading.Enums;

namespace Turbo.Rooms.Grains.WiredTrading;

/// <summary>
/// One trade with wired: a deposit into a chest, or a contract's payment or trade. What is
/// offered, and whether it was accepted.
/// </summary>
internal sealed class WiredTradeSession
{
    public required RoomId RoomId { get; init; }

    /// <summary>The chest a deposit goes into; the contract or box for a contract's trade.</summary>
    public required RoomObjectId TargetId { get; init; }

    /// <summary>What a deposit takes; unused for a contract's trade.</summary>
    public WiredChestKind Kind { get; init; }

    /// <summary>
    /// How much more the chest took when the deposit opened: items, or credits for a credit
    /// chest. Unused for a contract's trade.
    /// </summary>
    public int FreeCapacity { get; init; }

    /// <summary>The contract's trade; null for a deposit.</summary>
    public WiredContractTradeRequest? Contract { get; init; }

    /// <summary>When the trade opened, in Unix milliseconds (<c>@transaction.start_time</c>).</summary>
    public long StartedAtMs { get; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    /// <summary>The offered items as the inventory held them when offered, in offer order.</summary>
    public List<FurnitureItemSnapshot> Offer { get; } = [];

    /// <summary>The furni the chests set aside for the player, as the window shows them.</summary>
    public ImmutableArray<FurnitureItemSnapshot> HeldItems { get; set; } = [];

    public int HeldCoins { get; set; }

    /// <summary>How many times the contract's reward is set aside.</summary>
    public int HeldTimes { get; set; }

    /// <summary>The chests asked to set something aside, which are told when the trade is over.</summary>
    public HashSet<RoomObjectId> HeldInChests { get; } = [];

    /// <summary>
    /// The offer meets the requirements more often than the chests can reward: it stays in the
    /// window, and cannot be accepted.
    /// </summary>
    public bool IsOutOfFunds { get; set; }

    /// <summary>
    /// The first press; the trade goes through on the second, and what is offered stays as it is
    /// from here (official client capture 2026-12-25, qlab-ctx62: neither offering another nor
    /// taking one back got an answer, and the trade took what was there).
    /// </summary>
    public bool IsAccepted { get; set; }

    /// <summary>
    /// Wired cancelled it; it ends when the grace period runs out, unless the same stack opens
    /// a new trade first, which then takes its place without the window closing.
    /// </summary>
    public bool IsCancelPending { get; set; }
}

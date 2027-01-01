using System.Text.Json.Serialization;
using Turbo.Primitives.Players.Enums;

namespace Turbo.Primitives.Furniture.ExtraData;

/// <summary>
/// What a present gives when it was bought as a membership: days of one, or furni on top of the
/// opener's Builders Club limit (an upgrade gives no days). Such a present holds no furniture row.
/// </summary>
public sealed record PresentMembership
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public required SubscriptionType Subscription { get; init; }

    public int Days { get; init; }

    /// <summary>Builders Club only: how many furni it adds to what the opener may borrow.</summary>
    public int FurniLimitIncrease { get; init; }

    /// <summary>
    /// The offer's name key. The client names the opened present by it, and knows a Builders Club
    /// one by how it starts (<see cref="Catalog.BuildersClubProductCodes"/>).
    /// </summary>
    public required string ProductCode { get; init; }
}

using Turbo.Primitives.Networking;
using Turbo.Primitives.WiredTrading.Snapshots;

namespace Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;

public record SelfDonateItemMessage : IMessageEvent
{
    public required ChestItemTypeSnapshot Type { get; init; }
    public required int Amount { get; init; }
}

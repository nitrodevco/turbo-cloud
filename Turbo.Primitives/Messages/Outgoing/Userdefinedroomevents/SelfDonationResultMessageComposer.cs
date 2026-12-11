using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.WiredTrading.Enums;

namespace Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;

/// <summary>The answer to <c>SelfDonateItem</c> (the client's <c>SelfDonationTool.onSelfDonationResult</c>).</summary>
[GenerateSerializer, Immutable]
public sealed record SelfDonationResultMessageComposer : IComposer
{
    [Id(0)]
    public required SelfDonationResultType Result { get; init; }
}

using Orleans;
using Turbo.Primitives.Networking.Capabilities;

namespace Turbo.Primitives.Messages.Outgoing.Inventory.Avatareffect;

/// <summary>
/// The effect the player now wears, -1 for none, sent once a select is taken. Flash's avatar
/// editor reads it, the port's inventory too; the room learns from the avatar effect message.
/// Habbo's packet, but sent only to a client that asks (<c>effects.selected</c>): Flash's
/// handler declares the expired event as its parameter (<c>AvatarEditorMessageHandler.as:197</c>)
/// and throws on this one, which ends reading the rest of what arrived with it.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record AvatarEffectSelectedMessageComposer : ICapabilityComposer
{
    [Id(0)]
    public required int Type { get; init; }

    public string Capability => ClientCapabilities.EFFECT_SELECTED;
}

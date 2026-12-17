using Orleans;

namespace Turbo.Primitives.Rooms.Events.Player;

/// <summary>A player pressed "Skip" and took the control of their camera back from wired.</summary>
[GenerateSerializer]
public sealed record PlayerWiredCameraSkippedEvent : PlayerEvent;

using Orleans;

namespace Turbo.Primitives.Furniture.Interactions;

/// <summary>Drop the resolution a resolution furni runs.</summary>
[GenerateSerializer, Immutable]
public sealed record ResetResolutionInteraction : FurnitureInteraction;

using Turbo.Primitives.Rooms.Copies;

namespace Turbo.Admin.Api.Contracts;

/// <summary>The room built from a copy, and what came of the copy.</summary>
public sealed record RoomCopyBuiltResponse(int RoomId, string Name, RoomCopyPlan Plan);

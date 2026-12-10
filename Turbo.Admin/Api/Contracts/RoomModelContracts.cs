using System.Collections.Generic;

namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// A room model as the panel lists it: its size as it compiles, where people come in, and how
/// many rooms are built on it. <see cref="Error"/> says why a model that does not read is left
/// out of the hotel; its size is then 0.
/// </summary>
public sealed record RoomModelItem(
    int Id,
    string Name,
    int Width,
    int Height,
    int Tiles,
    int DoorX,
    int DoorY,
    int DoorRotation,
    bool Enabled,
    bool Custom,
    int Rooms,
    string? Error
);

/// <summary>One page of the room models, and how many matched in all.</summary>
public sealed record RoomModelListResponse(
    int Total,
    int Page,
    int PageSize,
    ListOrder Order,
    IReadOnlyList<RoomModelItem> Models,
    bool CanManage
);

/// <summary>A room model with its heightmap, one row a line.</summary>
public sealed record RoomModelDetail(RoomModelItem Item, string Model);

/// <summary>A room model to add or change. Whether it is a room's own is never the panel's to say.</summary>
public sealed record RoomModelRequest(
    string? Name,
    string? Model,
    int? DoorX,
    int? DoorY,
    int? DoorRotation,
    bool? Enabled
);

/// <summary>The hotel's room models as a file keeps them, each as it is added or changed.</summary>
public sealed record RoomModelExportResponse(IReadOnlyList<RoomModelRequest> Models);

/// <summary>
/// The models of an exported file to take in, matched by name. <see cref="Overwrite"/> changes
/// the ones the hotel has already; without it they are left as they are.
/// </summary>
public sealed record RoomModelImportRequest(
    IReadOnlyList<RoomModelRequest>? Models,
    bool? Overwrite
);

/// <summary>A model of an imported file that was left out, and why.</summary>
public sealed record RoomModelImportRefusal(string Name, string Reason);

/// <summary>What an import did: how many it added, changed and left as they were, and which it refused.</summary>
public sealed record RoomModelImportResponse(
    int Added,
    int Updated,
    int Skipped,
    IReadOnlyList<RoomModelImportRefusal> Refused
);

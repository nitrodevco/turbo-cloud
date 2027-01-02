using System;

namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// A table of the database to back up: its rows (MySQL's estimate when
/// <see cref="RowsEstimated"/>) and, when the database says, the room it takes and the room
/// freeing up its space could give back.
/// </summary>
public sealed record DatabaseTableItem(
    string Name,
    long Rows,
    bool RowsEstimated,
    long? Bytes,
    long? FreeBytes
);

/// <summary>The database's tables, by name.</summary>
public sealed record DatabaseTablesResponse(DatabaseTableItem[] Tables);

/// <summary>
/// A backup built in the panel, kept to download until <see cref="KeptUntilUtc"/>:
/// <c>GET /api/admin/database/backups/{id}/file</c>.
/// </summary>
public sealed record DatabaseBackupItem(
    Guid Id,
    string FileName,
    string[] Tables,
    long Rows,
    long Bytes,
    int BuiltById,
    string BuiltByName,
    DateTime BuiltAtUtc,
    DateTime KeptUntilUtc
);

/// <summary>The backups kept to download, the newest first, and how long each is kept.</summary>
public sealed record DatabaseBackupsResponse(DatabaseBackupItem[] Items, int KeepMinutes);

/// <summary>The names of the tables chosen: to back up, or to free up the space of.</summary>
public sealed record DatabaseTablesRequest(string[]? Tables);

/// <summary>A table whose space was freed up: what it gave back, or why it could not be done.</summary>
public sealed record DatabaseOptimizedItem(string Name, long FreedBytes, string? Error);

/// <summary>The tables chosen, in the database's order, each with what came of it.</summary>
public sealed record DatabaseOptimizedResponse(DatabaseOptimizedItem[] Tables);

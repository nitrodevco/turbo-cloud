namespace Turbo.Admin.Tables;

/// <summary>
/// A table staff had rebuilt: the room it gave back to the disk, and why it could not be rebuilt,
/// when it could not.
/// </summary>
internal sealed record OptimizedTable(string Name, long FreedBytes, string? Error);

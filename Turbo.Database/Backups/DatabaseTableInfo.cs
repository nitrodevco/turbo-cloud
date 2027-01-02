namespace Turbo.Database.Backups;

/// <summary>
/// A table of the database as <see cref="DatabaseDump.TablesAsync"/> finds it: its name, how many
/// rows it holds (MySQL's own estimate when <paramref name="RowsEstimated"/>) and, when the
/// database says, the room its data and indexes take and the room its file has besides, most of it
/// where deleted rows were (<see cref="Tables.TableOptimizer"/> gives that back to the disk).
/// </summary>
public sealed record DatabaseTableInfo(
    string Name,
    long Rows,
    bool RowsEstimated,
    long? Bytes,
    long? FreeBytes
);

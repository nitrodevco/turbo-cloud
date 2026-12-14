using System.Collections.Generic;

namespace Turbo.Database.Backups;

/// <summary>
/// A table's rows as <see cref="DatabaseDumpReader"/> read them from SQL: each row's values under
/// its columns' names (any case), as text, bytes or null. No rows is a table the file creates and
/// fills with nothing.
/// </summary>
public sealed record DatabaseDumpTable(
    string Name,
    IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows
);

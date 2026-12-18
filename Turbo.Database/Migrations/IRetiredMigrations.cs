using System.Collections.Generic;

namespace Turbo.Database.Migrations;

/// <summary>
/// A context that shipped migrations and took them back. A database that applied one keeps what
/// it did: the migrator neither refuses it as one a newer version made nor counts the migration
/// as applied, and takes its row out of the history the next time it may write there
/// (<see cref="DatabaseMigrator"/>).
/// </summary>
public interface IRetiredMigrations
{
    /// <summary>The ids of the migrations taken back.</summary>
    IReadOnlySet<string> RetiredMigrations { get; }
}

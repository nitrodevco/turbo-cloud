namespace Turbo.Primitives.Updates.Enums;

/// <summary>What the updater does now.</summary>
public enum HotelUpdateStep
{
    /// <summary>Getting the new version and building it. The hotel runs on.</summary>
    Building,

    /// <summary>Seeing whether the new version takes the installed plugins and the database, and whether a backup fits.</summary>
    Checking,

    /// <summary>The hotel counts down to its restart.</summary>
    Counting,

    /// <summary>The hotel is closed, and its database is backed up.</summary>
    BackingUp,

    /// <summary>The database is brought to the new version.</summary>
    Migrating,

    /// <summary>The new version starts.</summary>
    Starting,

    /// <summary>It didn't come up: the database and the version before it are put back.</summary>
    Restoring,
}

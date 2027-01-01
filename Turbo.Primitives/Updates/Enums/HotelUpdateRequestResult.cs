namespace Turbo.Primitives.Updates.Enums;

/// <summary>What became of something asked of the updater.</summary>
public enum HotelUpdateRequestResult
{
    /// <summary>The updater has it, and starts at once.</summary>
    Asked,

    /// <summary>It is still to begin on what it was asked before.</summary>
    Busy,

    /// <summary>No updater on this server listens to the panel.</summary>
    NoUpdater,
}

namespace Turbo.Admin.ClientUpdates;

/// <summary>How a step of a client update ended (<see cref="ClientUpdateService"/>).</summary>
internal enum ClientUpdateResult
{
    /// <summary>It was done, or begun.</summary>
    Done,

    /// <summary>No rotated ids wait for a client.</summary>
    NothingPending,

    /// <summary>The countdown to the pending ids already runs; it is called off before they change.</summary>
    CountingDown,

    /// <summary>The build that finished was made with other ids than the pending ones.</summary>
    RevisionMismatch,
}

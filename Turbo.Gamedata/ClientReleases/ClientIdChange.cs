using System;
using System.Threading.Tasks;

namespace Turbo.Gamedata.ClientReleases;

/// <summary>The change to other packet ids a job is making, as the status and a build's report find it.</summary>
internal sealed class ClientIdChange(string revision)
{
    /// <summary>The revision it changes to.</summary>
    public string Revision { get; } = revision;

    /// <summary>When the ids are spoken, once players are being warned.</summary>
    public DateTime? ActivatesAtUtc { get; set; }

    /// <summary>Done when the client built elsewhere is published with them.</summary>
    public TaskCompletionSource Published { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
}

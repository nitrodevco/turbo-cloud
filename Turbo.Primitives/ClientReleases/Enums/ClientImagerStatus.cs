namespace Turbo.Primitives.ClientReleases.Enums;

/// <summary>How the service that draws the hotel's images is doing (<c>scripts/imager/serve.mjs</c>).</summary>
public enum ClientImagerStatus
{
    /// <summary>It does not run on this server.</summary>
    Absent,

    /// <summary>It runs, and no imager was built for it yet.</summary>
    Waiting,

    /// <summary>It starts the imager it was last given, beside the one that runs if there is one.</summary>
    Starting,

    /// <summary>An imager draws.</summary>
    Running,

    /// <summary>It runs, but no imager starts; it goes on trying.</summary>
    Down,
}

namespace Turbo.Primitives.ClientReleases.Enums;

/// <summary>How a build of the client reached the hotel.</summary>
public enum ClientReleaseSource
{
    /// <summary>Staff uploaded it. Only a release from before the hotel built its own is.</summary>
    Upload = 0,

    /// <summary>A build somewhere else sent it. Only a release from before is.</summary>
    Build = 1,

    /// <summary>The server built it from the hotel's repository.</summary>
    Repository = 2,
}

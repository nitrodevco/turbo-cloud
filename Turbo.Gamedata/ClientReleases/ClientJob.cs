namespace Turbo.Gamedata.ClientReleases;

/// <summary>What else is asked of the job that changes the client while it runs, filled in as it learns it.</summary>
internal sealed class ClientJob
{
    private volatile ClientIdChange? _change;
    private volatile int _releaseId;

    /// <summary>The change to other packet ids it is making; null when it makes none, or not yet.</summary>
    public ClientIdChange? Change
    {
        get => _change;
        set => _change = value;
    }

    /// <summary>The release it deploys; zero for none, or for one it is still building.</summary>
    public int ReleaseId
    {
        get => _releaseId;
        set => _releaseId = value;
    }
}

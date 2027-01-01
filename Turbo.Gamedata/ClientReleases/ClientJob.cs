namespace Turbo.Gamedata.ClientReleases;

/// <summary>What else is asked of the job that changes the client while it runs.</summary>
internal sealed class ClientJob
{
    private volatile int _releaseId;

    /// <summary>The release it deploys; zero while it is still building it.</summary>
    public int ReleaseId
    {
        get => _releaseId;
        set => _releaseId = value;
    }
}

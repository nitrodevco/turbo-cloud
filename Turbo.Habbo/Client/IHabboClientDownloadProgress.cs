namespace Turbo.Habbo.Client;

/// <summary>
/// Told how far the download of a release is, for a program that shows it. It is told from whichever
/// thread the download is on, one thing at a time; what it throws ends the download.
/// </summary>
public interface IHabboClientDownloadProgress
{
    /// <summary>The release's archive starts to come from <paramref name="url"/>: how large it is, when that is known.</summary>
    void Downloading(string url, HabboClientListing? listing, long? size);

    /// <summary>More of it came: <paramref name="bytes"/> so far.</summary>
    void Received(long bytes);

    /// <summary>It came whole, as its listing says it is when it has one; its files are checked next.</summary>
    void Checking(int files);

    /// <summary>One more of its files is what the release's manifest says.</summary>
    void Checked();
}

using System.Text.Json;
using Turbo.Gamedata.ClientReleases.Imager;

namespace Turbo.Tests.ClientReleases;

/// <summary>
/// The imager's service as the hotel sees it: the files <c>scripts/imager/serve.mjs</c> reads and
/// writes, whose own tests are in <c>scripts/tests/test_imager_service.py</c>.
/// </summary>
internal sealed class ImagerServiceStub(string releases) : IAsyncDisposable
{
    private static readonly TimeSpan LOOK = TimeSpan.FromMilliseconds(5);

    private readonly Lock _looking = new();
    private Timer? _timer;
    private string? _done;
    private string? _build;
    private string? _commit;

    public string Folder { get; } = Path.Combine(releases, ClientImager.FOLDER);

    /// <summary>Why no imager starts from here on; null while they do.</summary>
    public string? Fails { get; set; }

    /// <summary>The builds that are kept.</summary>
    public string[] Kept =>
        Directory.Exists(Folder)
            ? [.. Directory.EnumerateDirectories(Folder).Select(x => Path.GetFileName(x)).Order()]
            : [];

    /// <summary>What the hotel asked last; null when it asked nothing yet.</summary>
    public JsonElement? Wanted =>
        Path.Combine(Folder, "wanted.json") is var file && File.Exists(file)
            ? JsonDocument.Parse(File.ReadAllText(file)).RootElement
            : null;

    /// <summary>
    /// Runs from here on, and does at once what it is asked. Not on Windows, where a file can't be
    /// replaced while the other side reads it: the timer throws, and never ends its disposal.
    /// </summary>
    public void Start()
    {
        Directory.CreateDirectory(Folder);
        Say(null);
        _timer = new Timer(_ => Look(), null, LOOK, LOOK);
    }

    /// <summary>Writes the state, last seen some time ago.</summary>
    public void Say(string? request, TimeSpan ago = default)
    {
        var running = _build is null
            ? null
            : new
            {
                build = _build,
                commit = _commit,
                address = "127.0.0.1:3030",
                since = DateTime.UtcNow,
            };
        var file = Path.Combine(Folder, "state.json");

        File.WriteAllText(
            $"{file}.new",
            JsonSerializer.Serialize(
                new
                {
                    seenAt = DateTime.UtcNow - ago,
                    request,
                    failed = Fails,
                    running,
                    last = running is null ? null : new { build = _build, commit = _commit },
                    log = new[] { "12:00:00 The imager's service runs" },
                }
            )
        );
        File.Move($"{file}.new", file, overwrite: true);
    }

    public ValueTask DisposeAsync() => _timer?.DisposeAsync() ?? ValueTask.CompletedTask;

    private void Look()
    {
        lock (_looking)
        {
            if (
                Wanted is not { } wanted
                || Text(wanted, "request") is var request && request == _done
            )
                return;

            if (!wanted.GetProperty("run").GetBoolean())
                (_build, _commit) = (null, null);
            else if (Fails is null)
                (_build, _commit) = (Text(wanted, "build"), Text(wanted, "commit"));

            Say(_done = request);
        }
    }

    private static string Text(JsonElement wanted, string name) =>
        wanted.GetProperty(name).GetString()!;
}

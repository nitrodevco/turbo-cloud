using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Gamedata.Snapshots;

namespace Turbo.Primitives.Gamedata;

/// <summary>
/// What the hotel builds from the release of Habbo's HTML client it follows (the avatar data, the
/// Variable FX, the texts, the sounds, the window templates and theme, the chat styles): each bundle as it is,
/// and what the last build said.
/// </summary>
public interface IHabboClientBuilds
{
    public Task<HabboClientBuildSnapshot> GetAsync(CancellationToken ct);

    /// <summary>
    /// The window templates of the release followed that wait to be taken in, without building
    /// anything. Throws <see cref="System.InvalidOperationException"/> when no release is downloaded.
    /// </summary>
    public Task<HabboClientTemplatesPreview> PreviewTemplatesAsync(CancellationToken ct);

    /// <summary>
    /// What taking in each library <see cref="PreviewTemplatesAsync"/> lists would change: the
    /// hotel's bundle of it against the one the release followed would be built into, which is
    /// packed for it and not kept. Throws <see cref="System.InvalidOperationException"/> when no
    /// release is downloaded, or it has no window manager and so builds no templates.
    /// </summary>
    public Task<ImmutableArray<HabboClientTemplateComparison>> CompareTemplatesAsync(
        CancellationToken ct
    );

    /// <summary>
    /// An image a comparison names, as the hotel's bundle of the library has it
    /// (<paramref name="current"/>) or as the release followed would; null when it has none.
    /// </summary>
    public Task<byte[]?> ReadTemplateImageAsync(
        string library,
        string entry,
        bool current,
        CancellationToken ct
    );
}

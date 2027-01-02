using Turbo.Primitives.Players;

namespace Turbo.Primitives.Packs;

/// <summary>
/// Who writes a pack's content, for each editor's own history: the pack it comes from, and the
/// staff member who installed it (0 when the hotel gave what waited).
/// </summary>
public sealed record ContentActor(string PackKey, PlayerId Player)
{
    /// <summary>How an editor that logs a name names the pack: <c>pack:&lt;key&gt;</c>.</summary>
    public string Name => $"pack:{PackKey}";
}

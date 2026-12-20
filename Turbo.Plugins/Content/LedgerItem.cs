using System.Collections.Immutable;
using Turbo.Primitives.Plugins.Enums;

namespace Turbo.Plugins.Content;

/// <summary>
/// What the ledger keeps of one item of a plugin's content (<c>PluginContentItemEntity</c>,
/// without what names it): its state, the hash of the value the plugin gave or found, the
/// hotel's row, and what a waiting item lacks or why one was refused.
/// </summary>
internal sealed record LedgerItem(
    PluginContentState State,
    string? GivenHash,
    string? TargetId,
    ImmutableArray<string> Missing,
    string? Reason
);

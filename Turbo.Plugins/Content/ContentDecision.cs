using Turbo.Primitives.Plugins.Enums;

namespace Turbo.Plugins.Content;

/// <summary>
/// What the rules decide for one item (<see cref="PluginContentRules.Decide"/>): what the install
/// reports when it goes as decided, whether the section is to <see cref="Write"/> the item, the
/// hotel's row it is about (the row to write over, or the row it is; null for one to add) and
/// why, for an item left as it is.
/// </summary>
internal readonly record struct ContentDecision(
    PluginContentOutcome Outcome,
    bool Write,
    string? TargetId,
    string? Reason
);

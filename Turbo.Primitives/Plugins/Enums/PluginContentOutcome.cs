namespace Turbo.Primitives.Plugins.Enums;

/// <summary>What one install, or its dry run, does with one item of a plugin's <c>content/</c>.</summary>
public enum PluginContentOutcome
{
    /// <summary>Written to the hotel as a new row.</summary>
    Given = 0,

    /// <summary>The hotel has an equal row: recorded as the plugin's, nothing written.</summary>
    Adopted = 1,

    /// <summary>The hotel's row differs and is the hotel's own, or staff changed what the plugin gave: left as it is.</summary>
    Kept = 2,

    /// <summary>Something it names is missing: written once the hotel has it.</summary>
    Waiting = 3,

    /// <summary>The hotel's editor refused it, with why.</summary>
    Refused = 4,

    /// <summary>Staff removed what the plugin gave: it stays removed.</summary>
    Removed = 5,

    /// <summary>The row the plugin gave follows the plugin's new value.</summary>
    Updated = 6,

    /// <summary>The row is as the plugin has it: nothing to do.</summary>
    Unchanged = 7,

    /// <summary>The pack no longer has the item whose row the plugin gave: the row stays.</summary>
    Dropped = 8,

    /// <summary>The pack no longer has the item, and its row, still as given, was deleted as the install asked.</summary>
    Pruned = 9,
}

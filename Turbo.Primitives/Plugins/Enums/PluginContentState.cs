namespace Turbo.Primitives.Plugins.Enums;

/// <summary>
/// What the hotel's ledger says of one item of a plugin's <c>content/</c> between installs
/// (<c>docs/packs.md</c>, "The ledger").
/// </summary>
public enum PluginContentState
{
    /// <summary>The plugin wrote the row: it follows the plugin's value while staff leave it, and goes with the plugin's data.</summary>
    Given = 0,

    /// <summary>The hotel had the row already, equal to the plugin's: it follows the plugin's value, and stays when the plugin goes.</summary>
    Adopted = 1,

    /// <summary>The hotel has a row of its own under the item's key, with another value: never touched.</summary>
    Kept = 2,

    /// <summary>Something the item names is missing; it is written once the hotel has it.</summary>
    Waiting = 3,

    /// <summary>The hotel's editor refused the item, with why.</summary>
    Refused = 4,

    /// <summary>The plugin gave the row and staff removed it: it stays removed.</summary>
    Removed = 5,
}

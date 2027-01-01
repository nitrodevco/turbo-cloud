using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Players;

namespace Turbo.Primitives.Gamedata;

/// <summary>
/// The client's external variables (<see cref="GamedataFiles.EXTERNAL_VARIABLES"/>): its
/// configuration, kept by the hotel and served from the gamedata host. Staff edit, add and remove
/// them, or import a client config whole. Every change is a change set
/// (<see cref="IGamedataHistoryService"/>).
/// </summary>
public interface IGamedataVariableService
{
    /// <summary>Variables whose key or value holds the words, by key: a page of them.</summary>
    public Task<VariableSearchResult> SearchAsync(string? query, int page, CancellationToken ct);

    /// <summary>
    /// Sets a variable to a JSON value, adding it when there is none; one that followed a setting or
    /// a file stops. Throws <see cref="System.ArgumentException"/> for an empty or overlong key, or a
    /// value that isn't JSON.
    /// </summary>
    public Task<VariableEntrySnapshot> SaveAsync(
        string key,
        string value,
        PlayerId player,
        CancellationToken ct
    );

    /// <summary>
    /// Links a variable to a server setting or to the address of one of the hotel's gamedata files,
    /// adding it when there is none: the file then writes the setting's value, or the file's address
    /// by hash, and is built again whenever it changes. Neither unlinks it, keeping the value it had
    /// (a file's, its address that never changes). Throws <see cref="System.ArgumentException"/> for
    /// both at once, an unknown or secret setting, a file no variable can follow, or unlinking a
    /// variable there isn't.
    /// </summary>
    public Task<VariableEntrySnapshot> LinkAsync(
        string key,
        string? settingPath,
        string? file,
        PlayerId player,
        CancellationToken ct
    );

    /// <summary>
    /// The variables that follow each file's address, by file: every file a variable can follow,
    /// with no keys for one nothing follows.
    /// </summary>
    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> GetFileKeysAsync(
        CancellationToken ct
    );

    /// <summary>
    /// Makes the variable under this key the one that carries the file's address: it follows the
    /// file (added when there is none), and every other variable that did is unlinked, keeping the
    /// file's address that never changes. One change set. Throws
    /// <see cref="System.ArgumentException"/> for an empty or overlong key, or a file no variable
    /// can follow.
    /// </summary>
    public Task<VariableEntrySnapshot> SetFileKeyAsync(
        string file,
        string key,
        PlayerId player,
        CancellationToken ct
    );

    /// <summary>
    /// Habbo's variables whose key starts with the prefix (<c>notifications.new_feature.</c>), read
    /// from Habbo now, each written as JSON the way the hotel's is, beside the hotel's; and the
    /// hotel's under the prefix Habbo has none of. Changes nothing. Throws
    /// <see cref="System.ArgumentException"/> for an empty prefix, and
    /// <see cref="System.Net.Http.HttpRequestException"/> when Habbo can't be read.
    /// </summary>
    public Task<HabboVariablesPreview> PreviewHabboAsync(string prefix, CancellationToken ct);

    /// <summary>Removes a variable; false when there is none.</summary>
    public Task<bool> DeleteAsync(string key, PlayerId player, CancellationToken ct);

    /// <summary>
    /// What importing the config (a JSON object, as <c>nitro-config.json</c>) would do, removing the
    /// variables it lacks when asked. Throws <see cref="System.ArgumentException"/> when it isn't a
    /// JSON object, or asks to remove with no keys of its own.
    /// </summary>
    public Task<VariableImportPreview> PreviewImportAsync(
        string json,
        bool removeMissing,
        CancellationToken ct
    );

    /// <summary>
    /// Takes in every key of the config, added or changed. The hotel's other variables stay, or with
    /// <paramref name="removeMissing"/> are removed; a variable that follows a setting or a file,
    /// and the reception's (<c>landing.view.*</c>), stay either way. A config with no keys can't
    /// remove (<see cref="System.ArgumentException"/>). Null when the hotel already had
    /// everything; otherwise the change set made.
    /// </summary>
    public Task<GamedataChangeSetSnapshot?> ImportAsync(
        string json,
        bool removeMissing,
        PlayerId player,
        CancellationToken ct
    );

    /// <summary>
    /// Sets each variable to its JSON value, adding the ones the hotel lacks, as one change set by
    /// the player with <paramref name="summary"/>: what the server itself points the client at (a
    /// publish's addresses). A variable that follows a setting or a file, or one the hotel keeps,
    /// is left as it is. Null when every one already held its value. Throws
    /// <see cref="System.ArgumentException"/> for a value that isn't JSON.
    /// </summary>
    public Task<GamedataChangeSetSnapshot?> SetAsync(
        IReadOnlyDictionary<string, string> values,
        string summary,
        PlayerId player,
        CancellationToken ct
    );

    /// <summary>
    /// Follows the hotel to other addresses, each the one it had and the one it has: in every
    /// variable's value, what is at or under an old one is at the new one, in one change set by the
    /// player with <paramref name="summary"/>. What <see cref="SetAsync"/> leaves as it is stays here
    /// too. Null when none names an old address.
    /// </summary>
    public Task<GamedataChangeSetSnapshot?> MoveAddressesAsync(
        IReadOnlyDictionary<string, string> moved,
        string summary,
        PlayerId player,
        CancellationToken ct
    );

    /// <summary>The hotel's own values of the keys it has, a variable that follows a setting or a file left out.</summary>
    public Task<IReadOnlyDictionary<string, string>> GetValuesAsync(
        IReadOnlyCollection<string> keys,
        CancellationToken ct
    );

    /// <summary>
    /// Adds the variables (JSON values, as <see cref="ImportAsync"/> reads them) the hotel has none
    /// of, leaving every one it has as it is: a plugin's own, as it loads. One change set by nobody,
    /// with <paramref name="summary"/>; null when the hotel had them all.
    /// </summary>
    public Task<GamedataChangeSetSnapshot?> SeedAsync(
        IReadOnlyDictionary<string, string> values,
        string summary,
        CancellationToken ct
    );

    /// <summary>
    /// Removes the variables that still hold the value given, leaving any the hotel changed: a
    /// plugin's own, as it is uninstalled. One change set; null when none was left as given.
    /// </summary>
    public Task<GamedataChangeSetSnapshot?> RemoveUnchangedAsync(
        IReadOnlyDictionary<string, string> values,
        string summary,
        PlayerId player,
        CancellationToken ct
    );

    /// <summary>
    /// Gives each variable that still holds its change's <see cref="GamedataValueChange.From"/> its
    /// <see cref="GamedataValueChange.To"/> (JSON values), or removes it when that is null, leaving any
    /// the hotel changed or linked: a plugin's own, as a new version of it gives another value or
    /// none. One change set by nobody, with <paramref name="summary"/>; null when none was left as given.
    /// </summary>
    public Task<GamedataChangeSetSnapshot?> ReplaceUnchangedAsync(
        IReadOnlyDictionary<string, GamedataValueChange> changes,
        string summary,
        CancellationToken ct
    );
}

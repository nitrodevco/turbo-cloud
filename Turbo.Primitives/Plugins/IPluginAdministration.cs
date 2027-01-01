using System;
using System.Collections.Immutable;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Players;
using Turbo.Primitives.Plugins.Content;
using Turbo.Primitives.Policies;

namespace Turbo.Primitives.Plugins;

/// <summary>
/// The plugins this server knows of, for the admin panel: what each is, whether it loaded and
/// what it added, and the operator's hand on them - reload one, scan the folder again, turn one
/// off or on (remembered across restarts), install a package and uninstall one. Who may do which is the
/// caller's to check; every change here is the server's whole plugin set.
/// </summary>
public interface IPluginAdministration
{
    /// <summary>
    /// Whether <see cref="InstallAsync"/> is allowed at all (<c>Turbo:Plugin:UploadEnabled</c>).
    /// Off unless the operator turns it on: a package is server code.
    /// </summary>
    public bool UploadEnabled { get; }

    /// <summary>The largest package <see cref="InstallAsync"/> takes, in bytes.</summary>
    public long MaxUploadBytes { get; }

    /// <summary>Every plugin found on disk, and every folder whose manifest could not be read.</summary>
    public ImmutableArray<PluginSnapshot> List();

    /// <summary>
    /// Everything the plugin contributes, for the extension inspector: what its last load
    /// registered (a failed one: up to where it failed), clashes with other live plugins, and what
    /// clients report of its client half. Null when no plugin has the key.
    /// </summary>
    public PluginContributions? ContributionsOf(string key);

    /// <summary>
    /// Loads the plugin again from its folder, then the plugins that depend on it; the others keep
    /// running. New code of a plugin that requires a restart waits for one
    /// (<see cref="PluginSnapshot.WaitingVersion"/>), which the message says, as it does of an
    /// install or turning one on. Null when no plugin has the key.
    /// </summary>
    public Task<PluginActionResult?> ReloadAsync(string key, CancellationToken ct);

    /// <summary>Scans the plugin folders again: loads new and changed plugins, unloads removed ones.</summary>
    public Task<PluginActionResult> RescanAsync(CancellationToken ct);

    /// <summary>
    /// Turns the plugin on or off, and remembers it across restarts. Off unloads it (refused
    /// while a plugin that depends on it is loaded); on loads it. Null when no plugin has the key.
    /// </summary>
    public Task<PluginActionResult?> SetEnabledAsync(
        string key,
        bool enabled,
        CancellationToken ct
    );

    /// <summary>
    /// Installs a plugin package: a zip with <c>manifest.json</c> and the plugin's assembly at
    /// its root. The manifest is checked before anything on disk changes; an installed plugin
    /// with the same key is replaced, and the plugin is loaded. <paramref name="refuse"/> is
    /// shown what the package holds (<see cref="PluginPackage"/>), still before anything changes,
    /// and gives the reason to refuse it, or null to go on: who may install which kind of
    /// package is the caller's to decide. Once the plugin has loaded, what its <c>content/</c>
    /// folder brings is installed into the hotel as <paramref name="content"/> says
    /// (<c>docs/packs.md</c>), and the result carries what became of each item.
    /// </summary>
    public Task<PluginActionResult> InstallAsync(
        Stream package,
        Func<PluginPackage, string?> refuse,
        PluginContentOptions content,
        CancellationToken ct
    );

    /// <summary>
    /// The dry run of <see cref="InstallAsync"/>: the package is unpacked beside the plugin
    /// folder and checked as an install checks it, and its content is planned against the hotel
    /// as it is now. Nothing is put in place and nothing is written; a package that would be
    /// refused answers why.
    /// </summary>
    public Task<PluginActionResult> PlanInstallAsync(
        Stream package,
        Func<PluginPackage, string?> refuse,
        PluginContentOptions content,
        CancellationToken ct
    );

    /// <summary>
    /// The earlier versions of the plugin kept to roll back to (<c>Turbo:Plugin:KeepVersions</c>),
    /// newest first, without the one installed.
    /// </summary>
    public ImmutableArray<string> VersionsOf(string key);

    /// <summary>
    /// Installs a kept earlier version again, as a package is installed (<paramref name="refuse"/>
    /// and <paramref name="content"/> as for <see cref="InstallAsync"/>); the version it replaces
    /// is kept in turn. Null when the plugin has no such version kept.
    /// </summary>
    public Task<PluginActionResult?> RollbackAsync(
        string key,
        string version,
        Func<PluginPackage, string?> refuse,
        PluginContentOptions content,
        CancellationToken ct
    );

    /// <summary>
    /// The dry run of <see cref="RollbackAsync"/>, as <see cref="PlanInstallAsync"/> is of an
    /// install. Null when the plugin has no such version kept.
    /// </summary>
    public Task<PluginActionResult?> PlanRollbackAsync(
        string key,
        string version,
        Func<PluginPackage, string?> refuse,
        PluginContentOptions content,
        CancellationToken ct
    );

    /// <summary>The kinds of content a plugin can bring to this server, in the order they are installed.</summary>
    public ImmutableArray<ContentSectionInfo> ContentSections { get; }

    /// <summary>
    /// The keys of the hotel's rows of a content section, as a new plugin would hold them, to
    /// choose from; null for a section this server has not.
    /// </summary>
    public Task<ImmutableArray<string>?> ContentKeysAsync(string section, CancellationToken ct);

    /// <summary>
    /// How the plugin's content stands in the hotel: what the ledger holds of it, and what its
    /// folder brings now. Null when no plugin has the key.
    /// </summary>
    public Task<PluginContentStatus?> ContentOfAsync(string key, CancellationToken ct);

    /// <summary>
    /// Installs the content of the plugin as it is on disk, again or for the first time: for a
    /// plugin whose folder was put there by hand, and to try again what was left waiting or
    /// refused. <paramref name="refuse"/> and <paramref name="content"/> as for
    /// <see cref="InstallAsync"/>, or the plan alone with <paramref name="dryRun"/>. Null when no
    /// plugin has the key.
    /// </summary>
    public Task<PluginActionResult?> InstallContentAsync(
        string key,
        Func<PluginPackage, string?> refuse,
        PluginContentOptions content,
        bool dryRun,
        CancellationToken ct
    );

    /// <summary>
    /// The dry run of <see cref="UninstallAsync"/>: what uninstalling the plugin would take away,
    /// and why it can't be uninstalled now, if it can't. Changes nothing. Null when no plugin has
    /// the key.
    /// </summary>
    public Task<PluginUninstallPlan?> PlanUninstallAsync(string key, CancellationToken ct);

    /// <summary>
    /// Unloads the plugin, then deletes its folder, the earlier versions kept of it and the GitHub
    /// links it was installed from. With <see cref="PluginUninstallMode.DeleteData"/> its data goes
    /// too (<see cref="IPluginDataOwner"/>); kept, a reinstall picks it up again. Refused while
    /// the plugin is loading, an install is running, another installed plugin depends on it, or it
    /// is a development plugin. Null when no plugin has the key.
    /// </summary>
    public Task<PluginActionResult?> UninstallAsync(
        string key,
        PluginUninstallMode mode,
        PlayerId actor,
        CancellationToken ct
    );

    /// <summary>
    /// Writes the plugin's tables, their definitions and rows, as SQL to <paramref name="output"/>,
    /// to keep before deleting its data. False when no plugin has the key.
    /// </summary>
    public Task<bool> ExportDataAsync(string key, Stream output, CancellationToken ct);
}

/// <summary>What uninstalling a plugin takes away besides its code.</summary>
public enum PluginUninstallMode
{
    /// <summary>Its folder, kept versions and links; its tables, settings and grants stay for a reinstall.</summary>
    KeepData,

    /// <summary>Everything <see cref="KeepData"/> does, and its tables, settings and grants.</summary>
    DeleteData,
}

/// <summary>
/// What uninstalling <see cref="Plugin"/> would take away: <see cref="Files"/> (its folder and the
/// earlier versions kept, as the plugin folder names them), <see cref="Sources"/> (the GitHub
/// repositories linked to it) and, with its data, <see cref="Data"/>. <see cref="Notes"/> say what
/// could not be looked at; <see cref="Refusal"/> is why it can't be uninstalled now, null when it can.
/// </summary>
public sealed record PluginUninstallPlan(
    PluginSnapshot Plugin,
    ImmutableArray<string> Files,
    ImmutableArray<string> Sources,
    ImmutableArray<PluginDataItem> Data,
    ImmutableArray<string> Notes,
    string? Refusal
);

/// <summary>How a plugin stands right now.</summary>
public enum PluginStateType
{
    /// <summary>Running.</summary>
    Loaded,

    /// <summary>
    /// Its last load failed (its code does not compile, or it threw as it started);
    /// <see cref="PluginSnapshot.Error"/> says why.
    /// </summary>
    Failed,

    /// <summary>
    /// Refused: its folder holds an executable file, or its code does what plugins may not
    /// (docs/plugin-loading.md); <see cref="PluginSnapshot.Error"/> says what. Not tried again
    /// until its files change.
    /// </summary>
    Rejected,

    /// <summary>Turned off by the operator; not loaded until turned on.</summary>
    Disabled,

    /// <summary>On disk and not loaded yet (found after the last scan).</summary>
    NotLoaded,
}

/// <summary>One plugin, as the admin panel shows it.</summary>
/// <param name="Key">The manifest's key; for a folder whose manifest is unreadable, the folder's name.</param>
/// <param name="Folder">The folder's name (dev plugins: its full path).</param>
/// <param name="Error">Why the manifest could not be read, or why its last load failed.</param>
/// <param name="Capabilities">The client capabilities it registered.</param>
/// <param name="IncomingHeaders">The headers of the incoming packets it reads.</param>
/// <param name="OutgoingHeaders">The headers of the outgoing packets it writes.</param>
/// <param name="Migrations">The database migrations applied for its tables, oldest first.</param>
/// <param name="Policies">
/// The game policies it registered; one whose <c>SharedWith</c> is not empty conflicts with
/// another plugin's of the same kind (both run, in order).
/// </param>
/// <param name="WaitingVersion">
/// The version on disk whose code starts as the server restarts, as that of a plugin that requires
/// a restart does (docs/plugin-loading.md); null when none waits. <c>Version</c> runs until then
/// when the plugin is loaded.
/// </param>
public sealed record PluginSnapshot(
    string Key,
    string? Name,
    string? Version,
    string? Author,
    string Folder,
    bool Dev,
    PluginStateType State,
    string? Error,
    ImmutableArray<string> Dependencies,
    ImmutableArray<string> Capabilities,
    ImmutableArray<int> IncomingHeaders,
    ImmutableArray<int> OutgoingHeaders,
    ImmutableArray<string> Migrations,
    DateTime? LoadedAtUtc,
    ImmutableArray<RegisteredPolicy> Policies = default,
    string? WaitingVersion = null
);

/// <summary>
/// What a package holds, as installing it sees it before anything on disk changes.
/// <see cref="CodeFile"/> is what makes it code, null for a data plugin: the assembly its manifest
/// names, or the first file that is not data (data is JSON, text, Markdown and PNG, GIF, JPEG or
/// WebP images; a page or script a client could run is not). <see cref="ReplacesCode"/>: it replaces
/// an installed plugin that has an assembly. <see cref="Gamedata"/>: it brings external texts or
/// variables (its <c>gamedata/</c> folder). <see cref="Content"/>: the sections of hotel data its
/// <c>content/</c> folder brings, by name.
/// </summary>
public sealed record PluginPackage(
    string Key,
    string Name,
    string Version,
    string? CodeFile,
    bool ReplacesCode,
    bool Gamedata,
    ImmutableArray<string> Content
)
{
    /// <summary>Server or client code goes in place, or comes out: neither is a data plugin's doing.</summary>
    public bool HasCode => CodeFile is not null || ReplacesCode;
}

/// <summary>
/// What an action did: whether it worked, what to tell the operator, and the plugin after it.
/// <see cref="Content"/> is what became of the plugin's content, item by item, for an action
/// that installed or planned it; null for one that did not, or for a plugin that brings none.
/// </summary>
public sealed record PluginActionResult(
    bool Ok,
    string Message,
    PluginSnapshot? Plugin,
    PluginContentReport? Content = null
);

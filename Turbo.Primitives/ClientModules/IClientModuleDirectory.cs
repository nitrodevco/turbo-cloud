using System;
using System.Collections.Immutable;

namespace Turbo.Primitives.ClientModules;

/// <summary>
/// The client modules the hotel has now, as the host sees them: the plugins' registrations
/// (<see cref="IClientModuleRegistry"/>, bound to each plugin's folder), the list clients are
/// sent, and the files the gamedata host serves.
/// </summary>
public interface IClientModuleDirectory
{
    /// <summary>Every module now, by key; what a client that accepted <c>client.modules</c> is sent.</summary>
    ImmutableArray<ClientModuleSnapshot> Modules { get; }

    /// <summary>Raised after a module is added or taken away.</summary>
    event System.Action? Changed;

    /// <summary>
    /// Adds a module; disposing the handle takes it away. Throws as
    /// <see cref="IClientModuleRegistry.Register"/> does.
    /// </summary>
    IDisposable Add(ClientModuleSource source);

    /// <summary>
    /// Serves the plugin <paramref name="key"/>'s files from <paramref name="root"/>, its
    /// <c>wwwroot/</c>, whether or not it registers a module: a theme or data-only plugin whose
    /// variables name them. Its <c>wwwroot/src/</c> is served (<see cref="FindFile"/>) and its
    /// <c>wwwroot/template-patches.json</c> (<see cref="PatchFileOf"/>), nothing else of the folder.
    /// Disposing the handle stops it. Clients are sent no module for it.
    /// </summary>
    IDisposable AddFiles(string key, string root);

    /// <summary>
    /// The full path of a file a plugin serves: its built module under the module's name, or
    /// <paramref name="path"/> under its <c>wwwroot/src/</c>; null when no module or files are served
    /// under the key, the path leaves the folder, names a hidden file or folder or a JavaScript
    /// file, or there is no such file.
    /// </summary>
    string? FindFile(string key, string path);

    /// <summary>
    /// The full path of the plugin <paramref name="key"/>'s window patches, its
    /// <c>wwwroot/template-patches.json</c>, served at <c>patches/&lt;hash&gt;</c>; null when it has
    /// none or the plugin is not served.
    /// </summary>
    string? PatchFileOf(string key);

    /// <summary>The SHA-256 of a file <see cref="FindFile"/> answered, lowercase hex; kept while the file is unchanged.</summary>
    string HashOf(string fullPath);

    /// <summary>
    /// The address clients load a file a plugin serves at (<see cref="FindFile"/>), by its hash;
    /// null when there is no such file.
    /// </summary>
    string? AddressOf(string key, string path);

    /// <summary>
    /// Where clients load the files the plugin <paramref name="key"/> serves, ending in <c>/</c>: what a
    /// path in its <c>wwwroot/src/</c> is read against (<c>styles/logo.png</c>), served or not yet.
    /// </summary>
    string FilesAddressOf(string key);
}

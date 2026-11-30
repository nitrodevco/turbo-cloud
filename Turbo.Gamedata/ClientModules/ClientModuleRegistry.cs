using System;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Plugins;
using Turbo.Primitives.ClientModules;

namespace Turbo.Gamedata.ClientModules;

/// <summary>
/// The client modules the hotel's plugins brought (<see cref="IClientModuleDirectory"/>). Each is
/// the file the server built from the plugin's sources, served beside the files of its plugin's
/// <c>wwwroot/src/</c> by the gamedata host, under <see cref="PluginFileAddresses.FilesOf"/>; its
/// address names the module's SHA-256 (<c>?v=</c>), so a browser keeps a version for good and loads
/// the next one when it changes. No JavaScript is served from a <c>wwwroot/</c>: the only code a
/// client is given is a module the server built. The address starts with
/// <see cref="GamedataConfig.PublicUrl"/> when the hotel set one, and is site-relative otherwise. A
/// registry reached outside a plugin has no folder to serve from and refuses <see cref="Register"/>:
/// plugins are given one bound to their own folder. A loaded plugin's <c>wwwroot/src/</c> is served
/// under its key even when it registers no module (<see cref="AddFiles"/>), for a theme or data-only
/// plugin whose variables name its files, and its <c>wwwroot/template-patches.json</c> at
/// <c>patches/&lt;hash&gt;</c> (<see cref="PatchFileOf"/>); nothing else of the folder is served.
/// </summary>
internal sealed class ClientModuleRegistry(
    IOptionsMonitor<GamedataConfig> config,
    ILogger<ClientModuleRegistry> logger
) : IClientModuleDirectory, IClientModuleRegistry
{
    /// <summary>How much of the hash the address carries: enough to tell versions apart.</summary>
    public const int VERSION_LENGTH = 16;

    /// <summary>What a browser runs as code, never served from a <c>wwwroot/</c>.</summary>
    private static readonly string[] SCRIPTS = [".js", ".mjs", ".cjs"];

    private readonly Lock _lock = new();
    private readonly ConcurrentDictionary<
        string,
        (long Length, DateTime Written, string Hash)
    > _hashes = new(StringComparer.OrdinalIgnoreCase);
    private ImmutableSortedDictionary<string, ClientModuleSource> _modules =
        ImmutableSortedDictionary.Create<string, ClientModuleSource>(
            StringComparer.OrdinalIgnoreCase
        );

    /// <summary>The folders served for plugins that register no module, by key.</summary>
    private ImmutableDictionary<string, string> _files = ImmutableDictionary.Create<string, string>(
        StringComparer.OrdinalIgnoreCase
    );

    public event Action? Changed;

    public ImmutableArray<ClientModuleSnapshot> Modules =>
        [.. _modules.Values.Select(Snapshot).OfType<ClientModuleSnapshot>()];

    public IDisposable Register(string key, string relativePath) =>
        throw new InvalidOperationException(
            "Only a plugin can register a client module, through the registry its host services give it: it is served from the plugin's own folder."
        );

    public IDisposable Add(ClientModuleSource source)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (string.IsNullOrWhiteSpace(source.Key))
            throw new ArgumentException("A client module needs its plugin's key.", nameof(source));

        var entry = Normalize(source.Entry);

        if (
            entry.Length == 0
            || entry.Split('/').Any(x => x.Length == 0 || x[0] == '.')
            || !File.Exists(source.Module)
        )
            throw new ArgumentException(
                $"The client module {source.Key} is served as {source.Entry} from the file the server built, {source.Module}, and there is none.",
                nameof(source)
            );

        source = source with
        {
            Root = Path.GetFullPath(source.Root),
            Entry = entry,
            Module = Path.GetFullPath(source.Module),
        };

        lock (_lock)
        {
            if (_modules.ContainsKey(source.Key))
                throw new InvalidOperationException(
                    $"The plugin {source.Key} already has a client module."
                );

            _modules = _modules.Add(source.Key, source);
        }

        var options = config.CurrentValue;

        if (!options.Enabled && string.IsNullOrWhiteSpace(options.PublicUrl))
            logger.LogWarning(
                "Client module {Key} registered, but the gamedata host is off (Turbo:Gamedata:Enabled), so clients can't load it",
                source.Key
            );
        else
            logger.LogInformation(
                "Client module {Key}@{Version} registered: {Entry}",
                source.Key,
                source.Version,
                source.Entry
            );

        Changed?.Invoke();

        return new Registration(this, source);
    }

    public IDisposable AddFiles(string key, string root)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new ArgumentException("Served files need their plugin's key.", nameof(key));

        var folder = Path.GetFullPath(root);

        lock (_lock)
            _files = _files.SetItem(key, folder);

        logger.LogInformation("Plugin {Key} serves its files from {Root}", key, folder);

        return new Handle(() => RemoveFiles(key, folder));
    }

    private void RemoveFiles(string key, string folder)
    {
        lock (_lock)
        {
            // Only this folder: a newer one under the same key is left alone.
            if (!_files.TryGetValue(key, out var current) || current != folder)
                return;

            _files = _files.Remove(key);
        }

        foreach (var path in _hashes.Keys.Where(x => IsUnder(folder, x)))
            _hashes.TryRemove(path, out _);
    }

    public string? FindFile(string key, string path)
    {
        if (_modules.TryGetValue(key, out var source))
            return string.Equals(Normalize(path), source.Entry, StringComparison.OrdinalIgnoreCase)
                ? Built(source)
                : Resolve(Served(source.Root), path);

        return WwwrootOf(key) is { } root ? Resolve(Served(root), path) : null;
    }

    public string? PatchFileOf(string key) =>
        WwwrootOf(key) is { } root
            ? Resolve(root, PluginGamedataSeeds.TEMPLATE_PATCHES_FILE)
            : null;

    /// <summary>The <c>wwwroot/</c> the plugin <paramref name="key"/> is served from; null while it is not.</summary>
    private string? WwwrootOf(string key) =>
        _modules.TryGetValue(key, out var source) ? source.Root
        : _files.TryGetValue(key, out var root) ? root
        : null;

    /// <summary>The folder of a plugin's <paramref name="wwwroot"/> clients are served (<see cref="PluginFileAddresses.SOURCE"/>).</summary>
    private static string Served(string wwwroot) =>
        Path.Combine(wwwroot, PluginFileAddresses.SOURCE);

    public string HashOf(string fullPath)
    {
        var info = new FileInfo(fullPath);
        var length = info.Length;
        var written = info.LastWriteTimeUtc;

        if (
            _hashes.TryGetValue(fullPath, out var known)
            && known.Length == length
            && known.Written == written
        )
            return known.Hash;

        using var stream = info.OpenRead();
        var hash = Convert.ToHexStringLower(SHA256.HashData(stream));

        _hashes[fullPath] = (length, written, hash);

        return hash;
    }

    private void Remove(ClientModuleSource source)
    {
        lock (_lock)
        {
            // Only this registration: a newer one under the same key is left alone.
            if (!_modules.TryGetValue(source.Key, out var current) || current != source)
                return;

            _modules = _modules.Remove(source.Key);
        }

        foreach (var path in _hashes.Keys.Where(x => IsUnder(source.Root, x)))
            _hashes.TryRemove(path, out _);

        _hashes.TryRemove(source.Module, out _);

        logger.LogInformation("Client module {Key} taken away", source.Key);

        Changed?.Invoke();
    }

    /// <summary>The module as clients are told of it; null while its built file is gone.</summary>
    private ClientModuleSnapshot? Snapshot(ClientModuleSource source)
    {
        var file = Built(source);

        if (file is null)
            return null;

        var hash = HashOf(file);

        return new ClientModuleSnapshot
        {
            Key = source.Key,
            Url = Address(source.Key, source.Entry, hash),
            Version = source.Version,
            Sha256 = hash,
        };
    }

    /// <summary>
    /// The address clients load a file of a plugin's <c>wwwroot/src/</c> at, the plugin's
    /// <c>wwwroot/</c> being <paramref name="root"/>, by its hash (cached for good, a new one when it
    /// changes); null when <paramref name="path"/> is not a file there.
    /// </summary>
    public string? AddressOf(string key, string root, string path)
    {
        var file = Resolve(Served(root), path);

        return file is null ? null : Address(key, path, HashOf(file));
    }

    public string? AddressOf(string key, string path) =>
        FindFile(key, path) is { } file ? Address(key, path, HashOf(file)) : null;

    /// <summary>
    /// The address clients load a plugin's window patches at, its <c>wwwroot/template-patches.json</c>
    /// under <paramref name="root"/>, by its hash (<see cref="PluginFileAddresses.PATCHES"/>);
    /// null when it has none.
    /// </summary>
    public string? PatchesAddressOf(string key, string root) =>
        Resolve(root, PluginGamedataSeeds.TEMPLATE_PATCHES_FILE) is { } file
            ? $"{FilesAddressOf(key)}{PluginFileAddresses.PATCHES}/{HashOf(file)[..VERSION_LENGTH]}"
            : null;

    public string FilesAddressOf(string key) => $"{Host}{PluginFileAddresses.FilesOf(key)}";

    /// <summary><see cref="GamedataConfig.PublicUrl"/> without its last <c>/</c>; empty when the hotel set none.</summary>
    private string Host =>
        string.IsNullOrWhiteSpace(config.CurrentValue.PublicUrl)
            ? string.Empty
            : config.CurrentValue.PublicUrl.TrimEnd('/');

    private string Address(string key, string path, string hash)
    {
        var escaped = string.Join('/', Normalize(path).Split('/').Select(Uri.EscapeDataString));

        return $"{FilesAddressOf(key)}{escaped}?v={hash[..VERSION_LENGTH]}";
    }

    private static string? Built(ClientModuleSource source) =>
        File.Exists(source.Module) ? source.Module : null;

    /// <summary>
    /// The full path of <paramref name="path"/> under <paramref name="root"/>; null when it leaves
    /// the folder, names a hidden file or folder (<c>.git</c>, <c>.env</c>), is JavaScript (a
    /// client runs only the modules the server built), or is not a file. The
    /// root is compared in its full form, as the file is: a plugin folder named relatively or with
    /// the other separator (<c>../plugins</c>, <c>E:/plugins</c>) holds its files too.
    /// </summary>
    internal static string? Resolve(string root, string path)
    {
        var normalized = Normalize(path);

        if (
            normalized.Length == 0
            || normalized.Split('/').Any(x => x.Length == 0 || x[0] == '.')
            || SCRIPTS.Contains(Path.GetExtension(normalized), StringComparer.OrdinalIgnoreCase)
        )
            return null;

        root = Path.GetFullPath(root);

        var full = Path.GetFullPath(Path.Combine(root, normalized));

        return IsUnder(root, full) && File.Exists(full) ? full : null;
    }

    private static string Normalize(string path) => path.Replace('\\', '/').TrimStart('/');

    private static bool IsUnder(string root, string full) =>
        full.StartsWith(
            root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase
        );

    private sealed class Registration(ClientModuleRegistry owner, ClientModuleSource source)
        : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
                owner.Remove(source);
        }
    }

    private sealed class Handle(Action release) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
                release();
        }
    }
}

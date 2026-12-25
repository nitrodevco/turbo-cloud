using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Turbo.Assets;
using Turbo.Assets.Hab;

namespace Turbo.Habbo.Client;

/// <summary>
/// The window template bundles of a release of Habbo's HTML client, packed from its libraries
/// (<see cref="ClientTemplates"/>) with the UI theme (<see cref="Theme.ClientTheme"/>) in the window
/// manager's. Nothing here is kept: what holds the bundles writes them.
/// </summary>
public static partial class ReleaseTemplates
{
    /// <summary>The libraries with a bundle of their own, built from what the hotel keeps of them: never packed as templates.</summary>
    public static readonly HashSet<string> OWN_BUILDS =
    [
        with(StringComparer.Ordinal),
        ClientLibraries.AVATAR,
        ClientLibraries.VISUALIZATION,
        ClientLibraries.LOCALIZATION,
        ClientLibraries.CHAT,
    ];

    /// <summary>The libraries of a release, by path, in order.</summary>
    public static List<KeyValuePair<string, string>> Habs(HabboClientRelease release) =>
        [
            .. release
                .FileHashes.Where(x => x.Key.EndsWith(".hab", StringComparison.Ordinal))
                .OrderBy(x => x.Key, StringComparer.Ordinal),
        ];

    /// <summary>The hash of a release's libraries a template bundle's revision ends with.</summary>
    public static string HashOf(List<KeyValuePair<string, string>> habs) =>
        Convert.ToHexStringLower(
            SHA256.HashData(
                Encoding.UTF8.GetBytes(string.Join("\n", habs.Select(x => $"{x.Key}={x.Value}")))
            )
        )[..32];

    /// <summary>The library a path of the release is: its file name without <c>.hab</c>.</summary>
    public static string LibraryOf(string path) => LibraryNamePattern().Replace(path, "");

    /// <summary>
    /// A release's template bundles, the UI theme in the window manager's, none of them kept: one for
    /// each library with a layout, and the window manager's, of those <paramref name="wanted"/>. A
    /// library packs the same alone as with the others. <paramref name="unread"/> is told each
    /// library that could not be read, and why. Null when the release has no window manager, which
    /// every library draws from (<see cref="NoWindowManager"/>).
    /// </summary>
    public static ClientTemplates.Packed? Pack(
        HabboClientRelease release,
        Func<string, bool> wanted,
        Action<string, string> unread,
        Action<string> note,
        ILogger logger
    )
    {
        var libraries = new List<(string Name, HabLibrary Hab)>();
        HabLibrary? windowManager = null;

        foreach (var (path, _) in Habs(release))
        {
            var name = LibraryOf(path);

            if (
                OWN_BUILDS.Contains(name)
                || (name != ClientTemplates.WINDOW_MANAGER && !wanted(name))
                || release.Read(path) is not { } data
            )
                continue;

            HabLibrary hab;

            try
            {
                hab = HabLibrary.Read(data, name);
            }
            catch (AssetFormatException ex)
            {
                unread(name, $"{path} could not be read: {ex.Message}");

                continue;
            }

            if (name == ClientTemplates.WINDOW_MANAGER)
                windowManager = hab;

            if (
                wanted(name)
                && (name == ClientTemplates.WINDOW_MANAGER || ClientTemplates.HasLayouts(hab))
            )
                libraries.Add((name, hab));
        }

        if (windowManager is null)
            return null;

        var packed = ClientTemplates.Pack(release.Version, libraries, windowManager);

        if (
            wanted(ClientTemplates.WINDOW_MANAGER)
            && packed.Bundles.GetValueOrDefault(ClientTemplates.WINDOW_MANAGER)
                is { } windowManagerFiles
        )
            WithTheme(windowManagerFiles, windowManager, note, logger);

        return packed;
    }

    public static string NoWindowManager(HabboClientRelease release) =>
        $"Habbo's HTML client {release.Version} has no window manager library: the templates are not built.";

    /// <summary>
    /// The UI theme (<see cref="Theme.ClientTheme"/>) put into the window manager's bundle: its
    /// sheet, the sheet's frames and <c>theme-variants.json</c> beside the templates, and its sprites
    /// named in the asset data. Each row of the library the theme has no variant for is noted.
    /// </summary>
    private static void WithTheme(
        Dictionary<string, byte[]> files,
        HabLibrary windowManager,
        Action<string> log,
        ILogger logger
    )
    {
        Theme.ClientThemeFiles? theme;

        try
        {
            theme = Theme.ClientTheme.Build(windowManager);
        }
        catch (FormatException ex)
        {
            logger.LogWarning(
                ex,
                "The UI theme could not be built from the window manager library"
            );
            log($"The UI theme could not be built: {ex.Message}");

            return;
        }

        if (theme is null)
            return;

        foreach (var row in theme.LeftOut)
            log($"The UI theme has no variant for {row}.");

        var assetFile = $"{ClientTemplates.WINDOW_MANAGER}.json";
        var assetData = JsonNode.Parse(files[assetFile])!.AsObject();
        var assets = new JsonArray([
            .. (assetData["assets"] as JsonArray ?? [])
                .Where(x =>
                    x?["name"]?.GetValue<string>().StartsWith("theme-", StringComparison.Ordinal)
                    == false
                )
                .Select(x => x!.DeepClone()),
            .. theme.AssetNames.Select(x => (JsonNode)new JsonObject { ["name"] = x }),
        ]);

        assetData["assets"] = assets;
        files[assetFile] = ClientLibraries.Json(assetData);

        foreach (var (name, data) in theme.Files)
            files[name] = data;
    }

    [GeneratedRegex(@"^.*/|\.hab$")]
    private static partial Regex LibraryNamePattern();
}

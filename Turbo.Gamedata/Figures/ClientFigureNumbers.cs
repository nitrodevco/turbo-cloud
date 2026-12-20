using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using Microsoft.Extensions.Logging;
using Turbo.Assets;
using Turbo.Assets.Nitro;
using Turbo.Gamedata.Habbo.Client;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;

namespace Turbo.Gamedata.Figures;

/// <summary>
/// The pieces and colours the client's avatar render library has built in (its
/// <c>figure-data.json</c>, from Habbo's <c>HabboAvatarFigure.xml</c>): the placeholder figure and
/// what it is drawn from. The client lays the hotel's figure data over them, so a row of the
/// hotel's own must not take one of their numbers. Read from the hotel's copy of the library as it
/// is, and again when that file changes; none while the hotel has no copy.
/// </summary>
internal sealed class ClientFigureNumbers(
    IAssetBundleStore store,
    ILogger<ClientFigureNumbers> logger
)
{
    private const string FIGURE_DATA = "figure-data.json";

    private readonly Lock _gate = new();
    private Read _read = new(default, 0, [], []);

    /// <summary>The numbers of the client's own pieces.</summary>
    public IReadOnlySet<int> Sets => Current().Sets;

    /// <summary>The numbers of the client's own colours.</summary>
    public IReadOnlySet<int> Colors => Current().Colors;

    private Read Current()
    {
        var file = new FileInfo(
            store.FullPathOf(AssetBundleKind.Template, ClientBundleBuilder.AVATAR_LIBRARY)
        );

        lock (_gate)
        {
            if (!file.Exists)
                return _read = new(default, 0, [], []);

            if (_read.Written == file.LastWriteTimeUtc && _read.Length == file.Length)
                return _read;

            var sets = new HashSet<int>();
            var colors = new HashSet<int>();

            try
            {
                var bundle = NitroBundle.Read(File.ReadAllBytes(file.FullName));

                if (
                    bundle.Files.TryGetValue(FIGURE_DATA, out var data)
                    && JsonNode.Parse(data) is JsonObject figures
                )
                {
                    colors.UnionWith(Ids(figures["palettes"], "colors"));
                    sets.UnionWith(Ids(figures["setTypes"], "sets"));
                }
            }
            catch (Exception ex) when (ex is IOException or AssetFormatException or JsonException)
            {
                logger.LogWarning(
                    ex,
                    "The avatar render library's own figure data could not be read from {File}; none of its numbers are held back",
                    file.FullName
                );
            }

            return _read = new(file.LastWriteTimeUtc, file.Length, sets, colors);
        }
    }

    /// <summary>The ids of every item in <paramref name="field"/> of each of the groups.</summary>
    private static IEnumerable<int> Ids(JsonNode? groups, string field) =>
        (groups as JsonArray ?? [])
            .OfType<JsonObject>()
            .SelectMany(x => x[field] as JsonArray ?? [])
            .OfType<JsonObject>()
            .Select(x =>
                x["id"] is JsonValue id && id.TryGetValue<int>(out var number) ? number : -1
            )
            .Where(x => x >= 0);

    private sealed record Read(
        DateTime Written,
        long Length,
        HashSet<int> Sets,
        HashSet<int> Colors
    );
}

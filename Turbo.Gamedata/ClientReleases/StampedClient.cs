using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Turbo.Primitives.Networking.Protocol;

namespace Turbo.Gamedata.ClientReleases;

/// <summary>
/// A build as this hotel's own client: its packet ids, its public key and the address of its
/// configuration in a file named by its content, and the page changed to load that one. Everything
/// else is as it was built.
/// </summary>
internal sealed class StampedClient : IDisposable
{
    /// <summary>The configuration the client ships with, which has every key; the hotel's own wins.</summary>
    private const string SHIPPED_CONFIGURATION = "/config/nitro-config.json";

    private const int NAME_DIGITS = 16;

    private readonly ClientBuildArchive _build;
    private readonly byte[] _hotel;
    private readonly byte[] _page;

    /// <param name="build">Disposed with this.</param>
    /// <param name="manifest">The ids and key it is given.</param>
    /// <param name="configurationUrl">Where the client loads the hotel's external variables.</param>
    public StampedClient(ClientBuildArchive build, ClientManifest manifest, string configurationUrl)
    {
        _build = build;
        Revision = manifest.Ids.Revision;
        Encrypted = manifest.Encryption is not null;
        _hotel = Encoding.UTF8.GetBytes(HotelScript(manifest, configurationUrl));
        HotelPath =
            $"assets/hotel-{Convert.ToHexStringLower(SHA256.HashData(_hotel))[..NAME_DIGITS]}.js";
        _page = Encoding.UTF8.GetBytes(
            Encoding
                .UTF8.GetString(build.Read(ClientBuildArchive.PAGE_FILE))
                .Replace(build.Record.Hotel!, HotelPath, StringComparison.Ordinal)
        );
        Hashes = build
            .Paths.Where(x => x != build.Record.Hotel)
            .Append(HotelPath)
            .Distinct(StringComparer.Ordinal)
            .ToDictionary(x => x, x => GamedataBytes.Hash(Read(x)), StringComparer.Ordinal);
    }

    /// <summary>The revision of its packet ids.</summary>
    public string Revision { get; }

    /// <summary>Whether it has the hotel's public key.</summary>
    public bool Encrypted { get; }

    /// <summary>The file with the hotel's ids and key: the page of no other client names it.</summary>
    public string HotelPath { get; }

    /// <summary>Every file to publish, by path, with the hash of its content.</summary>
    public IReadOnlyDictionary<string, string> Hashes { get; }

    public byte[] Read(string path) =>
        path == HotelPath ? _hotel
        : path == ClientBuildArchive.PAGE_FILE ? _page
        : _build.Read(path);

    public void Dispose() => _build.Dispose();

    private static string HotelScript(ClientManifest manifest, string configurationUrl)
    {
        var packets = JsonSerializer.Serialize(
            new
            {
                manifest.Ids.Revision,
                manifest.Encryption,
                manifest.Ids.Incoming,
                manifest.Ids.Outgoing,
            },
            JsonSerializerOptions.Web
        );
        var configuration = JsonSerializer.Serialize(
            new Dictionary<string, string[]>
            {
                ["nitro.config.url"] = [SHIPPED_CONFIGURATION, configurationUrl],
            }
        );

        // After the page's own settings, which name the configuration of whoever built it.
        return $"globalThis.NitroPackets={packets};\nObject.assign(globalThis.NitroConfig??={{}},{configuration});\n";
    }
}

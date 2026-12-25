using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;

namespace Turbo.Main.Startup;

/// <summary>
/// Where the hotel is, as <c>Turbo.Main setup --hotel</c> and <c>--addresses</c> read it: what the setup script
/// (<c>scripts/linux/setup.sh</c>) was told and the server keeps in its database, not in its
/// settings file. See <c>docs/installation.md</c>.
/// </summary>
internal sealed record SetupHotelFile
{
    /// <summary>Where the client connects to the game: <c>wss://play.example.com/ws</c>.</summary>
    public string GameUrl { get; init; } = "";

    /// <summary>Where players load the artwork from; null leaves it as the hotel has it.</summary>
    public AssetHost? Assets { get; init; }

    /// <summary>
    /// Only the address players load the artwork at, of an asset host that stays where it is; empty
    /// leaves it as the hotel has it.
    /// </summary>
    public string AssetsUrl { get; init; } = "";

    /// <summary>
    /// The addresses the hotel had, each with the one it has instead, for what else it told its
    /// client to load from them. The artwork's isn't needed: the hotel knows which it had.
    /// </summary>
    public IReadOnlyDictionary<string, string> Moved { get; init; } =
        ReadOnlyDictionary<string, string>.Empty;

    /// <summary>One of the panel's publish targets, which <see cref="AssetPublishTargetEdit"/> explains.</summary>
    internal sealed record AssetHost
    {
        public required AssetPublishProtocol Protocol { get; init; }

        public string Host { get; init; } = "";

        public int Port { get; init; }

        public string User { get; init; } = "";

        /// <summary>Null keeps the one the hotel has.</summary>
        public string? Password { get; init; }

        public string Folder { get; init; } = "";

        public required string PublicUrl { get; init; }

        public bool AllowSelfSigned { get; init; }
    }

    /// <exception cref="ArgumentException">There is no such file, or it can't be read as one.</exception>
    public static async Task<SetupHotelFile> ReadAsync(string path, CancellationToken ct)
    {
        try
        {
            var json = await File.ReadAllTextAsync(path, ct).ConfigureAwait(false);

            return JsonSerializer.Deserialize<SetupHotelFile>(json, READING)
                ?? throw new ArgumentException($"{path} is empty.");
        }
        catch (Exception ex)
            when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new ArgumentException($"{path} can't be read: {ex.Message}", ex);
        }
    }

    private static readonly JsonSerializerOptions READING = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };
}

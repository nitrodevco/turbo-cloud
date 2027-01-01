using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Turbo.Admin.Configuration;
using Turbo.Gamedata.Configuration;
using Turbo.Primitives.ClientReleases;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Players;
using Turbo.Primitives.Settings;
using Turbo.Web.Configuration;

namespace Turbo.Main.Startup;

/// <summary>
/// The part of <c>Turbo.Main setup</c> that says where the hotel is (<c>--hotel</c>, <c>--addresses</c>):
/// its addresses are those of its settings file, its client is told the ones only a client asks for
/// and follows the ones that moved, and the asset host is one of the panel's publish targets.
/// </summary>
internal static class SetupHotel
{
    /// <summary>What the panel finds the asset host under.</summary>
    private const string ASSET_HOST = "Asset host";

    private const string BADGES = "/badge/";

    /// <summary>The server's own changes, in the histories the hotel keeps: there may be no player yet.</summary>
    private static readonly PlayerId SERVER = new(0);

    private static readonly JsonSerializerOptions WRITING = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>The addresses the setup script writes in the settings file, and the panel can put another over.</summary>
    private static readonly string[] ADDRESSES =
    [
        Path(WebConfig.SECTION_NAME, nameof(WebConfig.SiteUrl)),
        Path(WebConfig.SECTION_NAME, nameof(WebConfig.ClientUrl)),
        Path(WebConfig.SECTION_NAME, nameof(WebConfig.AvatarImageUrl)),
        Path(GamedataConfig.SECTION_NAME, nameof(GamedataConfig.PublicUrl)),
        Path(AdminConfig.SECTION_NAME, nameof(AdminConfig.ClientLoginUrl)),
        Path(AdminConfig.SECTION_NAME, nameof(AdminConfig.ImagerUrl)),
    ];

    /// <summary>What else it writes there, likewise.</summary>
    private static readonly string[] OTHERS =
    [
        Path(WebConfig.SECTION_NAME, nameof(WebConfig.Enabled)),
        Path(WebConfig.SECTION_NAME, nameof(WebConfig.HotelName)),
        Path(WebConfig.SECTION_NAME, nameof(WebConfig.Discord), nameof(DiscordConfig.ClientId)),
        Path(WebConfig.SECTION_NAME, nameof(WebConfig.Discord), nameof(DiscordConfig.ClientSecret)),
        Path(GamedataConfig.SECTION_NAME, nameof(GamedataConfig.Enabled)),
        Path(GamedataConfig.SECTION_NAME, nameof(GamedataConfig.HabboDomain)),
    ];

    /// <summary>
    /// With <paramref name="onlyAddresses"/> the script asked for nothing else, so the panel keeps its
    /// word on the rest.
    /// </summary>
    /// <exception cref="ArgumentException">Something in the file can't be used.</exception>
    public static async Task ApplyAsync(
        IServiceProvider services,
        SetupHotelFile hotel,
        bool onlyAddresses,
        SetupConsole console,
        CancellationToken ct
    )
    {
        console.Say();
        console.Say("Telling the hotel where it is:");

        var publishing = services.GetRequiredService<IAssetPublishService>();
        var host = (await publishing.ListTargetsAsync(ct).ConfigureAwait(false)).MinBy(x => x.Id);

        await DropOverridesAsync(services, onlyAddresses, console, ct).ConfigureAwait(false);
        await MoveClientAsync(services, hotel, host, console, ct).ConfigureAwait(false);
        await TellClientAsync(services, hotel.GameUrl, console, ct).ConfigureAwait(false);

        if (hotel.Assets is { } assets)
            await SaveAssetHostAsync(publishing, assets, host, console, ct).ConfigureAwait(false);
        else if (hotel.AssetsUrl.Length > 0 && host is not null)
            await MoveAssetHostAsync(publishing, hotel.AssetsUrl, host, console, ct)
                .ConfigureAwait(false);

        // A deploy writes the address the client reads its configuration at into it.
        if (hotel.Moved.Count > 0)
            await services
                .GetRequiredService<IClientReleaseService>()
                .PublishAgainAtStartAsync(ct)
                .ConfigureAwait(false);
    }

    /// <summary>
    /// A value given in the panel wins over the file's, so an address asked for again and written
    /// there would change nothing.
    /// </summary>
    private static async Task DropOverridesAsync(
        IServiceProvider services,
        bool onlyAddresses,
        SetupConsole console,
        CancellationToken ct
    )
    {
        var settings = services.GetRequiredService<IServerSettings>();

        foreach (var path in onlyAddresses ? ADDRESSES : [.. ADDRESSES, .. OTHERS])
            if (await settings.ResetAsync(path, SERVER, ct).ConfigureAwait(false))
                console.Say($"  {path} is the settings file's again, not the panel's");
    }

    /// <summary>
    /// What the client loads from an address of the hotel's is among its external variables whole: the
    /// artwork a publish pointed it at, the starter rooms' pictures, and whatever staff added. They
    /// follow the hotel.
    /// </summary>
    private static async Task MoveClientAsync(
        IServiceProvider services,
        SetupHotelFile hotel,
        AssetPublishTargetSnapshot? host,
        SetupConsole console,
        CancellationToken ct
    )
    {
        var moved = new Dictionary<string, string>(hotel.Moved, StringComparer.Ordinal);
        var assets = hotel.Assets?.PublicUrl ?? hotel.AssetsUrl;

        if (assets.Length > 0 && host is { PublicUrl.Length: > 0 })
            moved[host.PublicUrl] = assets;

        var changeSet = await services
            .GetRequiredService<IGamedataVariableService>()
            .MoveAddressesAsync(moved, "Moved the hotel to other addresses", SERVER, ct)
            .ConfigureAwait(false);

        if (changeSet is not null)
            console.Say(
                $"  {changeSet.ChangeCount} of the client's variables have the new addresses"
            );
    }

    /// <summary>
    /// The addresses only the client asks for are among its external variables: where it connects,
    /// that the panel may draw previews in its page, and which imager draws the groups' badges. One
    /// there is no address for stays as the hotel has it.
    /// </summary>
    private static async Task TellClientAsync(
        IServiceProvider services,
        string game,
        SetupConsole console,
        CancellationToken ct
    )
    {
        var variables = services.GetRequiredService<IGamedataVariableService>();
        // As it is now that the panel's values are no longer over the file's.
        var admin = services.GetRequiredService<IOptionsMonitor<AdminConfig>>().CurrentValue;
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        if (game.Length > 0)
        {
            if (
                !Uri.TryCreate(game, UriKind.Absolute, out var address)
                || (address.Scheme != Uri.UriSchemeWs && address.Scheme != Uri.UriSchemeWss)
            )
                throw new ArgumentException(
                    $"The game connection's address starts with wss://, and {game} doesn't."
                );

            values[ClientAddressVariables.SOCKET] = Json(game);
        }

        if (admin.Enabled)
        {
            var origin = new Uri(admin.PanelUrl).GetLeftPart(UriPartial.Authority);
            var origins = await OriginsAsync(variables, ct).ConfigureAwait(false);

            if (!origins.Contains(origin))
                values[ClientAddressVariables.PREVIEW_ORIGINS] = Json(origins.Append(origin));
        }

        if (admin.ImagerUrl.Length > 0)
        {
            var badges = admin.ImagerUrl.TrimEnd('/') + BADGES;

            values[ClientAddressVariables.GROUP_BADGE] = Json($"{badges}%badgedata%.gif");
            values[ClientAddressVariables.GROUP_BADGE_IMAGE] = Json($"{badges}%imagerdata%.gif");
        }

        if (values.Count == 0)
            return;

        await variables
            .SetAsync(values, "Set the hotel's addresses", SERVER, ct)
            .ConfigureAwait(false);

        foreach (var (key, value) in values)
            console.Say($"  {key} is {value} for the client");
    }

    private static async Task<string[]> OriginsAsync(
        IGamedataVariableService variables,
        CancellationToken ct
    )
    {
        var values = await variables
            .GetValuesAsync([ClientAddressVariables.PREVIEW_ORIGINS], ct)
            .ConfigureAwait(false);

        try
        {
            return values.TryGetValue(ClientAddressVariables.PREVIEW_ORIGINS, out var json)
                ? JsonSerializer.Deserialize<string[]>(json) ?? []
                : [];
        }
        catch (JsonException)
        {
            // Another kind of value than the client reads there: as good as none.
            return [];
        }
    }

    /// <summary>
    /// Keeps the asset host and says whether it can be reached. One that can't is kept all the same:
    /// the panel's Publish page is where it is put right.
    /// </summary>
    private static async Task SaveAssetHostAsync(
        IAssetPublishService publishing,
        SetupHotelFile.AssetHost assets,
        AssetPublishTargetSnapshot? before,
        SetupConsole console,
        CancellationToken ct
    )
    {
        var edit = new PublishTargetEdit
        {
            Name = before?.Name ?? ASSET_HOST,
            Protocol = assets.Protocol,
            Host = assets.Host,
            Port = assets.Port,
            User = assets.User,
            Password = assets.Password,
            RemotePath = assets.Folder,
            PublicUrl = assets.PublicUrl,
            AllowSelfSigned = assets.AllowSelfSigned,
            // The panel's to change.
            CloudflareZoneId = before?.CloudflareZoneId ?? string.Empty,
        };
        var saved = before is null
            ? await publishing.CreateTargetAsync(edit, ct).ConfigureAwait(false)
            : await publishing.UpdateTargetAsync(before.Id, edit, ct).ConfigureAwait(false);
        var test = saved is null
            ? null
            : await publishing.TestAsync(saved.Id, ct).ConfigureAwait(false);

        console.Say(
            test is { Ok: true }
                ? $"  The artwork is published to {assets.PublicUrl}. {test.Message}"
                : $"  The asset host can't be reached ({test?.Message ?? "it is gone"}). Put it right in the admin panel, under Publish."
        );
    }

    /// <summary>Players load the artwork at another address, from the same place.</summary>
    private static async Task MoveAssetHostAsync(
        IAssetPublishService publishing,
        string publicUrl,
        AssetPublishTargetSnapshot host,
        SetupConsole console,
        CancellationToken ct
    )
    {
        await publishing
            .UpdateTargetAsync(
                host.Id,
                new PublishTargetEdit
                {
                    Name = host.Name,
                    Protocol = host.Protocol,
                    Host = host.Host,
                    Port = host.Port,
                    User = host.User,
                    RemotePath = host.RemotePath,
                    PublicUrl = publicUrl,
                    AllowSelfSigned = host.AllowSelfSigned,
                    CloudflareZoneId = host.CloudflareZoneId,
                },
                ct
            )
            .ConfigureAwait(false);

        console.Say($"  The artwork is at {publicUrl}");
    }

    private static string Json(object value) => JsonSerializer.Serialize(value, WRITING);

    private static string Path(params string[] parts) => ConfigurationPath.Combine(parts);
}

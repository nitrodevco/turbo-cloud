using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Turbo.Admin.Api;
using Turbo.Admin.Assets;
using Turbo.Admin.Backups;
using Turbo.Admin.Catalog;
using Turbo.Admin.Commands;
using Turbo.Admin.Configuration;
using Turbo.Admin.Content;
using Turbo.Admin.Content.Sections;
using Turbo.Admin.Links;
using Turbo.Admin.Live;
using Turbo.Admin.Media;
using Turbo.Admin.Moderation;
using Turbo.Admin.Notifications;
using Turbo.Admin.Performance;
using Turbo.Admin.Permissions;
using Turbo.Admin.Players;
using Turbo.Admin.Rooms;
using Turbo.Admin.Search;
using Turbo.Admin.Tables;
using Turbo.Admin.Telemetry;
using Turbo.Contracts.Plugins;
using Turbo.Primitives.Packs;
using Turbo.WebApi;

namespace Turbo.Admin;

/// <summary>
/// The admin panel's server side: an HTTP API beside the silo, sign-in by passkey only (made from
/// a setup link, <c>adminsetup</c>), and a remote command console that runs operator commands as
/// the signed-in player. The panel itself is a separate React app. Off unless
/// <c>Turbo:Admin:Enabled</c>.
/// </summary>
public sealed class AdminModule : IHostPluginModule
{
    public string Key => "turbo-admin";

    public void ConfigureServices(IServiceCollection services, HostApplicationBuilder builder)
    {
        services.Configure<AdminConfig>(builder.Configuration.GetSection(AdminConfig.SECTION_NAME));

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<AdminLinkPolicy>();
        services.AddSingleton<AdminSetupLinks>();
        services.AddSingleton<AdminOwners>();
        services.AddSingleton<AdminRoomQueries>();
        services.AddSingleton<AdminRoomVisits>();
        services.AddSingleton<AdminRoomBots>();
        services.AddSingleton<AdminRoomFurniture>();
        services.AddSingleton<AdminRoomPets>();
        services.AddSingleton<AdminClientTelemetry>();
        services.AddSingleton<AdminRoomEditor>();
        services.AddSingleton<AdminRoomModelEditor>();
        services.AddSingleton<AdminPlayerQueries>();
        services.AddSingleton<AdminSanctions>();
        services.AddSingleton<AdminTicketPolicy>();
        services.AddSingleton<AdminSiteAccounts>();
        services.AddSingleton<AdminCommandLogQueries>();
        services.AddSingleton<AdminChatlogQueries>();
        services.AddSingleton<AdminMessageQueries>();
        services.AddSingleton<AdminCurrencyLog>();
        services.AddSingleton<AdminReportQueries>();
        services.AddSingleton<AdminWordFilter>();
        services.AddSingleton<AdminCatalogQueries>();
        services.AddSingleton<AdminCatalogBuilder>();
        services.AddSingleton<AdminCatalogAudit>();
        services.AddSingleton<AdminCatalogImport>();
        services.AddSingleton<AdminJobs>();
        services.AddSingleton<DatabaseWorkLock>();
        services.AddSingleton<AdminTableOptimizer>();
        services.AddSingleton<AdminDatabaseBackups>();
        services.AddHostedService(sp => sp.GetRequiredService<AdminDatabaseBackups>());
        services.AddSingleton<AdminCatalogPageMerge>();
        services.AddSingleton<AdminCatalogAddFurni>();
        services.AddSingleton<AdminCatalogImages>();
        services.AddSingleton<MediaLibrary>();
        services.AddSingleton<AdminRewardTracks>();
        services.AddSingleton<AdminBadgeQueries>();
        services.AddSingleton<AdminNavigatorEditor>();
        services.AddSingleton<AdminGroupQueries>();
        services.AddSingleton<AdminPetEditor>();
        services.AddSingleton<AdminCurrencyEditor>();
        services.AddSingleton<AdminRecyclerEditor>();
        services.AddSingleton<AdminCurrencyNames>();
        services.AddSingleton<AdminQuestEditor>();
        services.AddSingleton<AdminPollEditor>();
        services.AddSingleton<IContentSection, CurrencyContentSection>();
        services.AddSingleton<IContentSection, RoomModelContentSection>();
        services.AddSingleton<IContentSection, NavigatorTabContentSection>();
        services.AddSingleton<IContentSection, NavigatorCategoryContentSection>();
        services.AddSingleton<IContentSection, EventCategoryContentSection>();
        services.AddSingleton<IContentSection, RecyclerLevelContentSection>();
        services.AddSingleton<IContentSection, RecyclerPrizeContentSection>();
        services.AddSingleton<IContentSection, RewardTrackContentSection>();
        services.AddSingleton<AssetFiles>();
        services.AddSingleton<IContentSection, ImageContentSection>();
        services.AddSingleton<IContentSection, SoundContentSection>();
        services.AddSingleton<IContentSection, PetContentSection>();
        services.AddSingleton<CatalogPageContentRows>();
        services.AddSingleton<IContentSection, CatalogPageContentSection>();
        services.AddSingleton<IContentSection, CatalogFrontPageContentSection>();
        services.AddSingleton<AdminSearchQueries>();
        services.AddSingleton<AdminNotificationQueries>();
        services.AddSingleton<ClientAssets>();
        services.AddHttpClient(ClientWindows.HTTP_CLIENT, http =>
            http.Timeout = TimeSpan.FromSeconds(30)
        );
        services.AddSingleton<ClientWindows>();
        services.AddSingleton<AdminBrokenAssets>();
        services.AddSingleton<BrokenAssetReportQueue>();
        services.AddHostedService(sp => sp.GetRequiredService<BrokenAssetReportQueue>());
        services.AddSingleton<PermissionViews>();
        services.AddSingleton<AdminActionLog>();
        services.AddSingleton<AdminLiveFeed>();
        services.AddHostedService(sp => sp.GetRequiredService<AdminLiveFeed>());
        services.AddSingleton<AdminPerformanceRecorder>();
        services.AddHostedService(sp => sp.GetRequiredService<AdminPerformanceRecorder>());
        services.AddSingleton<IWebApiRoutes, AdminApiRoutes>();
    }
}

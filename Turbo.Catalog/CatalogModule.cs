using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Turbo.Catalog.Configuration;
using Turbo.Catalog.Content;
using Turbo.Catalog.Editing;
using Turbo.Catalog.Marketplace;
using Turbo.Catalog.Providers;
using Turbo.Catalog.Reception;
using Turbo.Catalog.Vault;
using Turbo.Catalog.Vouchers;
using Turbo.Contracts.Plugins;
using Turbo.Database.Context;
using Turbo.Primitives.Catalog;
using Turbo.Primitives.Catalog.Editing;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Catalog.Marketplace;
using Turbo.Primitives.Catalog.Providers;
using Turbo.Primitives.Catalog.Tags;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Hotel;
using Turbo.Primitives.Plugins.Content;
using Turbo.Primitives.Vault;
using Turbo.Runtime.AssemblyProcessing;

namespace Turbo.Catalog;

public sealed class CatalogModule : IHostPluginModule
{
    public string Key => "turbo-catalog";

    public void ConfigureServices(IServiceCollection services, HostApplicationBuilder builder)
    {
        services.Configure<CatalogConfig>(
            builder.Configuration.GetSection(CatalogConfig.SECTION_NAME)
        );

        services
            .AddOptions<TargetedOfferConfig>()
            .Bind(builder.Configuration.GetSection(TargetedOfferConfig.SECTION_NAME))
            .Validate(
                x => x.Problem() is null,
                "Turbo:TargetedOffers is invalid: unique positive ids, a catalogue offer each, no negative prices, a limit of at least 1."
            )
            .ValidateOnStart();
        services
            .AddOptions<HabbiconConfig>()
            .Bind(builder.Configuration.GetSection(HabbiconConfig.SECTION_NAME))
            .PostConfigure(x =>
            {
                if (x.Collections.Count == 0 && x.HabboCollections)
                    x.Collections = HabboHabbicons.Collections();
            })
            .Validate(
                x => x.Problem() is null,
                "Turbo:Habbicons is invalid: unique collection and Habbicon ids, no negative prices."
            )
            .ValidateOnStart();
        services
            .AddOptions<ProductClaimConfig>()
            .Bind(builder.Configuration.GetSection(ProductClaimConfig.SECTION_NAME));
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ICatalogService, CatalogService>();
        services.AddSingleton<ICatalogEditService, CatalogEditService>();
        services.AddSingleton<IContentSection, CatalogRootContentSection>();
        services.AddSingleton<IBonusRareService, BonusRareService>();
        services.AddSingleton<IExpiringPageService, ExpiringPageService>();
        services.AddSingleton<IVoucherService, VoucherService>();
        services.AddSingleton<IMarketplaceService, MarketplaceService>();
        // The sources themselves (the marketplace's sales, a plugin's) are found by the scan.
        services.AddSingleton<IIncomeRewardSourceRegistry, IncomeRewardSourceRegistry>();
        services.AddSingleton<IAssemblyFeatureProcessor, IncomeRewardSourceFeatureProcessor>();
        services.AddSingleton<IIncomeRewardService, IncomeRewardService>();
        services.AddSingleton<IPromoArticleService, PromoArticleService>();
        services.AddSingleton<ICommunityGoalService, CommunityGoalService>();
        services.AddSingleton<IConcurrentUsersGoalService, ConcurrentUsersGoalService>();
        services.AddSingleton<IGiftWrappingProvider, GiftWrappingProvider>();
        services.AddSingleton<IRecyclerPrizeProvider, RecyclerPrizeProvider>();
        services.AddSingleton<ICatalogSnapshotProvider<NormalCatalog>>(
            sp => new CatalogSnapshotProvider<NormalCatalog>(
                sp.GetRequiredService<IDbContextFactory<TurboDbContext>>(),
                sp.GetRequiredService<ILogger<ICatalogSnapshotProvider<NormalCatalog>>>(),
                sp.GetRequiredService<IFurnitureDefinitionProvider>(),
                CatalogType.Normal
            )
        );
        services.AddSingleton<ICatalogSnapshotProvider<BuildersClubCatalog>>(
            sp => new CatalogSnapshotProvider<BuildersClubCatalog>(
                sp.GetRequiredService<IDbContextFactory<TurboDbContext>>(),
                sp.GetRequiredService<ILogger<ICatalogSnapshotProvider<BuildersClubCatalog>>>(),
                sp.GetRequiredService<IFurnitureDefinitionProvider>(),
                CatalogType.BuildersClub
            )
        );
    }
}

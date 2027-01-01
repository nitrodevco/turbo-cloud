using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Turbo.Contracts.Plugins;
using Turbo.Operations.Configuration;
using Turbo.Operations.Movements;
using Turbo.Operations.OnlineRewards;
using Turbo.Operations.Scheduling;
using Turbo.Operations.Updates;
using Turbo.Plugins;
using Turbo.Primitives.Availability;
using Turbo.Primitives.Moderation;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Updates;
using Turbo.Primitives.WiredTrading;
using Turbo.Runtime.AssemblyProcessing;

namespace Turbo.Operations;

/// <summary>
/// Running the hotel: sanctions, the word filter, the maintenance and shutdown countdown, the operator
/// commands (<c>docs/commands.md</c> section 4.1) that put them in staff's hands, and handing the
/// asset movement outbox and the scheduler's runs to plugins.
/// </summary>
public sealed class OperationsModule : IHostPluginModule
{
    public string Key => "turbo-operations";

    public void ConfigureServices(IServiceCollection services, HostApplicationBuilder builder)
    {
        services.Configure<OperationsConfig>(
            builder.Configuration.GetSection(OperationsConfig.SECTION_NAME)
        );
        services.Configure<OnlineRewardsConfig>(
            builder.Configuration.GetSection(OnlineRewardsConfig.SECTION_NAME)
        );
        services.Configure<UpdatesConfig>(
            builder.Configuration.GetSection(UpdatesConfig.SECTION_NAME)
        );

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ISanctionService, SanctionService>();
        services.AddSingleton<ICallForHelpService, CallForHelpService>();
        services.AddSingleton<IModerationToolService, ModerationToolService>();
        services.AddSingleton<IModerationIssueService, ModerationIssueService>();
        services.AddSingleton<IUserClassificationService, UserClassificationService>();
        services.AddSingleton<IWordFilter, WordFilter>();
        services.AddSingleton<ISelfDonationService, SelfDonationService>();

        // One instance answers as the availability and runs as the countdown's background loop.
        services.AddSingleton<HotelAvailabilityService>();
        services.AddSingleton<IHotelAvailability>(sp =>
            sp.GetRequiredService<HotelAvailabilityService>()
        );
        services.AddHostedService(sp => sp.GetRequiredService<HotelAvailabilityService>());

        // The countdown's notice follows it on a loop of its own (docs/client-capabilities.md).
        services.AddSingleton<HotelCountdownNoticeService>();
        services.AddSingleton<IHotelCountdownNotice>(sp =>
            sp.GetRequiredService<HotelCountdownNoticeService>()
        );
        services.AddHostedService(sp => sp.GetRequiredService<HotelCountdownNoticeService>());

        // The scripts that update and restart the hotel, which the server and they leave files for
        // (docs/linux-server.md).
        services.AddSingleton<IHotelUpdates, HotelUpdates>();
        services.AddHostedService<RestartHandoverService>();

        // Plugins register asset movement consumers; each dispatcher activation has its own
        // cursors (docs/movements.md).
        services.AddSingleton<AssetMovementConsumerRegistry>();
        services.AddSingleton<IAssetMovementConsumerRegistry>(sp =>
            sp.GetRequiredService<AssetMovementConsumerRegistry>()
        );
        services.AddTransient<AssetMovementDispatcher>();

        // The server's own consumer: every change to a wallet, kept while movements are recorded.
        services.AddSingleton<CurrencyLedger>();
        services.AddSingleton<CurrencyLedgerService>();
        services.AddHostedService(sp => sp.GetRequiredService<CurrencyLedgerService>());

        // Currency for time online, off until a hotel gives it rules (Turbo:OnlineRewards).
        services.AddSingleton<OnlineRewardService>();
        services.AddHostedService(sp => sp.GetRequiredService<OnlineRewardService>());

        // A plugin that undoes movements moves assets back through this (docs/movements.md).
        services.AddSingleton<IAssetReversalService, AssetReversalService>();

        // Plugins' scheduled tasks, run once per cluster by the scheduler grain (docs/plugin-scheduler.md).
        services.AddSingleton<ScheduledTaskHost>();
        services.AddHostedService(sp => sp.GetRequiredService<ScheduledTaskHost>());
        services.AddSingleton<IPluginStopping>(sp => sp.GetRequiredService<ScheduledTaskHost>());
        services.AddSingleton<IAssemblyFeatureProcessor, ScheduledTaskFeatureProcessor>();
    }
}

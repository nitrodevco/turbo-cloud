using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Turbo.Contracts.Plugins;
using Turbo.Players.Accounts;
using Turbo.Players.Configuration;
using Turbo.Players.Figures;
using Turbo.Players.Messenger;
using Turbo.Players.NameChange;
using Turbo.Players.Notifications;
using Turbo.Players.Onboarding;
using Turbo.Players.Permissions;
using Turbo.Players.Policies;
using Turbo.Players.Providers;
using Turbo.Players.Trading;
using Turbo.Primitives.Figures;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Accounts;
using Turbo.Primitives.Players.Messenger;
using Turbo.Primitives.Players.NameChange;
using Turbo.Primitives.Players.Notifications;
using Turbo.Primitives.Players.Onboarding;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Plugins;
using Turbo.Primitives.Policies;
using Turbo.Primitives.Trading;
using Turbo.Runtime.AssemblyProcessing;

namespace Turbo.Players;

public sealed class PlayerModule : IHostPluginModule
{
    public string Key => "turbo-players";

    public void ConfigureServices(IServiceCollection services, HostApplicationBuilder builder)
    {
        services.Configure<PlayerConfig>(
            builder.Configuration.GetSection(PlayerConfig.SECTION_NAME)
        );
        services.Configure<BadgeConfig>(builder.Configuration.GetSection(BadgeConfig.SECTION_NAME));
        services.Configure<TradingConfig>(
            builder.Configuration.GetSection(TradingConfig.SECTION_NAME)
        );
        services.Configure<PlayerNavigatorConfig>(
            builder.Configuration.GetSection(PlayerNavigatorConfig.SECTION_NAME)
        );

        services.AddSingleton<ICurrencyTypeProvider, CurrencyTypeProvider>();
        services.AddSingleton<IChatStyleProvider, ChatStyleProvider>();
        services.AddSingleton<IPlayerService, PlayerService>();
        services.AddSingleton<IPlayerNoticeService, PlayerNoticeService>();
        services.AddSingleton<IPlayerClothingService, PlayerClothingService>();
        services.AddSingleton<IPlayerFigurePolicy, PlayerFigurePolicy>();
        services.AddReplaceable<IPlayerTradePolicy, PlayerTradePolicy>();
        services.AddSingleton<GamePolicies>();
        services.AddSingleton<IGamePolicies>(sp => sp.GetRequiredService<GamePolicies>());
        services.AddSingleton<IAssemblyFeatureProcessor, GamePolicyFeatureProcessor>();
        services
            .AddOptions<PlayerConfig>()
            .Validate(x => x.NoticeTimeoutMs > 0, "Player notice timeout must be positive.")
            .Validate(
                x => x.AchievementOnlineIntervalSeconds > 0,
                "Achievement online interval must be positive."
            )
            .ValidateOnStart();
        services.AddSingleton<IMessengerService, MessengerService>();
        // The clock the permission grains and console read expiry against; tests swap in a fake.
        // Orleans may register one already, so this only fills the gap.
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IPermissionRegistryProvider, PermissionRegistryProvider>();
        services.AddSingleton<IPermissionEditService, PermissionEditService>();
        services.Configure<OwnerConfig>(builder.Configuration.GetSection(OwnerConfig.SECTION_NAME));
        services.AddSingleton<OwnerBootstrap>();
        services.AddSingleton<IOwnerBootstrap>(sp => sp.GetRequiredService<OwnerBootstrap>());
        services.AddHostedService<OwnerStartupService>();
        services.AddSingleton<IPlayerNamePolicy, PlayerNamePolicy>();
        services.AddSingleton<IPlayerAccountService, PlayerAccountService>();
        services.AddSingleton<IPlayerSafetyLockService, PlayerSafetyLockService>();
        services.Configure<OnboardingConfig>(
            builder.Configuration.GetSection(OnboardingConfig.SECTION_NAME)
        );
        services.AddSingleton<IPlayerNameChangeService, PlayerNameChangeService>();
        services.AddSingleton<IPlayerOnboardingService, PlayerOnboardingService>();
        services.AddSingleton<IAssemblyFeatureProcessor, PermissionNodeFeatureProcessor>();
        services.AddSingleton<IPluginDataOwner, PluginPermissionData>();
    }
}

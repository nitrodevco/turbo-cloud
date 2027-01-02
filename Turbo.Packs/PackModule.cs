using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Turbo.Contracts.Plugins;
using Turbo.Packs.Configuration;
using Turbo.Packs.Installing;
using Turbo.Primitives.Packs;

namespace Turbo.Packs;

public sealed class PackModule : IHostPluginModule
{
    public string Key => "turbo-packs";

    public void ConfigureServices(IServiceCollection services, HostApplicationBuilder builder)
    {
        services.Configure<PackConfig>(builder.Configuration.GetSection(PackConfig.SECTION_NAME));

        services.AddSingleton<PackStore>();
        services.AddSingleton<PackLedger>();
        services.AddSingleton<PackInstaller>();
        services.AddSingleton<IInstalledPacks>(sp => sp.GetRequiredService<PackInstaller>());
        services.AddSingleton<IPackRetry>(sp => sp.GetRequiredService<PackInstaller>());
        services.AddSingleton<IPacks, PackService>();
    }
}

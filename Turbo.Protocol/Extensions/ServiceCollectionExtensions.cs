using Microsoft.Extensions.DependencyInjection;
using Turbo.Primitives.Networking.Protocol;

namespace Turbo.Protocol.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddTurboProtocol(this IServiceCollection services)
    {
        services.AddSingleton<IPacketProtocol, PacketProtocol>();

        return services;
    }
}

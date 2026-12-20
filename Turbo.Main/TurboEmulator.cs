using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Catalog.Providers;
using Turbo.Primitives.Catalog.Tags;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Moderation;
using Turbo.Primitives.Navigator;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Networking.Protocol;
using Turbo.Primitives.Pets.Providers;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Quests.RewardTracks;
using Turbo.Primitives.Rooms.Providers;

namespace Turbo.Main;

public class TurboEmulator(
    ILogger<TurboEmulator> logger,
    IFurnitureDefinitionProvider furnitureProvider,
    ICatalogSnapshotProvider<NormalCatalog> catalogProvider,
    ICatalogSnapshotProvider<BuildersClubCatalog> buildersClubCatalogProvider,
    ICurrencyTypeProvider currencyTypeProvider,
    IRecyclerPrizeProvider recyclerPrizes,
    IAchievementCatalog achievements,
    IRewardTrackStore rewardTracks,
    IChatStyleProvider chatStyleProvider,
    INavigatorProvider topLevelContextProvider,
    IRoomModelProvider roomModelProvider,
    IPetBreedProvider petBreedProvider,
    IPetSpeechProvider petSpeechProvider,
    IAvatarEffectProvider avatarEffects,
    IWordFilter wordFilter,
    INetworkManager networkManager,
    IPacketProtocol protocol
) : IHostedService
{
    private readonly ILogger<TurboEmulator> _logger = logger;
    private readonly IFurnitureDefinitionProvider _furnitureProvider = furnitureProvider;
    private readonly ICatalogSnapshotProvider<NormalCatalog> _catalogProvider = catalogProvider;
    private readonly ICatalogSnapshotProvider<BuildersClubCatalog> _buildersClubCatalogProvider =
        buildersClubCatalogProvider;
    private readonly ICurrencyTypeProvider _currencyTypeProvider = currencyTypeProvider;
    private readonly IChatStyleProvider _chatStyleProvider = chatStyleProvider;
    private readonly INavigatorProvider _topLevelContextProvider = topLevelContextProvider;
    private readonly IRoomModelProvider _roomModelProvider = roomModelProvider;
    private readonly IPetBreedProvider _petBreedProvider = petBreedProvider;
    private readonly IPetSpeechProvider _petSpeechProvider = petSpeechProvider;
    private readonly IWordFilter _wordFilter = wordFilter;
    private readonly INetworkManager _networkManager = networkManager;

    public async Task StartAsync(CancellationToken ct)
    {
        try
        {
            await _furnitureProvider.ReloadAsync(ct).ConfigureAwait(false);
            await _catalogProvider.ReloadAsync(ct).ConfigureAwait(false);
            await _buildersClubCatalogProvider.ReloadAsync(ct).ConfigureAwait(false);
            await _currencyTypeProvider.ReloadAsync(ct).ConfigureAwait(false);
            await recyclerPrizes.ReloadAsync(ct).ConfigureAwait(false);
            await _chatStyleProvider.ReloadAsync(ct).ConfigureAwait(false);
            await _topLevelContextProvider.ReloadAsync(ct).ConfigureAwait(false);
            await _roomModelProvider.ReloadAsync(ct).ConfigureAwait(false);
            await _petBreedProvider.ReloadAsync(ct).ConfigureAwait(false);
            await _petSpeechProvider.ReloadAsync(ct).ConfigureAwait(false);
            await avatarEffects.ReloadAsync(ct).ConfigureAwait(false);
            await _wordFilter.ReloadAsync(ct).ConfigureAwait(false);
            // After the currencies: installing a pack checks every enabled achievement's reward
            // currency against them.
            await achievements.ReloadAsync(ct).ConfigureAwait(false);
            await rewardTracks.ReloadAsync(ct).ConfigureAwait(false);
            // Before the first connection: a client must be read with the ids it was built with.
            await protocol.ReloadAsync(ct).ConfigureAwait(false);
            await _networkManager.StartAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Emulator startup was cancelled.");

            throw;
        }
        catch (Exception ex)
        {
            _logger.LogCritical(ex, "Emulator failed to start!");

            throw;
        }
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Turbo StopAsync called.");

        return Task.CompletedTask;
    }
}

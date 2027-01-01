using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Plugins;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Catalog.Providers;
using Turbo.Primitives.Catalog.Tags;
using Turbo.Primitives.Commands;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Moderation;
using Turbo.Primitives.Navigator;
using Turbo.Primitives.Pets.Providers;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Rooms.Providers;
using Turbo.Primitives.Texts;

namespace Turbo.Operations.Commands;

public enum RefreshSubject
{
    Catalog,
    Texts,
    Furni,
    Navigator,
    Currencies,
    ChatStyles,
    RoomModels,
    PetBreeds,
    Achievements,
    Plugins,
    Filter,
    PetSpeech,
    Effects,
}

public sealed record RefreshArguments(RefreshSubject Subject);

/// <summary>
/// <c>:refresh subject</c>. Has the hotel read one thing it caches from the database again, after
/// a hand edit: one command with a subject, not one command per cache. Not <c>:reload</c>, which the
/// client runs itself (it saves and reloads the room). A subject is here only
/// because something holds it in memory; a reload that fails keeps what was loaded, as each
/// provider does for itself.
/// </summary>
[Command(
    "refresh",
    Description = "Read the catalog, texts, furniture, filter words and the like from the database again",
    Category = CommandCategories.ADMINISTRATION
)]
[RequiresPermission(PermissionNodes.Command.RELOAD)]
public sealed class RefreshCommand(
    ICatalogSnapshotProvider<NormalCatalog> normalCatalog,
    ICatalogSnapshotProvider<BuildersClubCatalog> buildersClubCatalog,
    IHotelTextProvider textProvider,
    IFurnitureDefinitionProvider furnitureDefinitionProvider,
    INavigatorProvider navigatorProvider,
    ICurrencyTypeProvider currencyTypeProvider,
    IChatStyleProvider chatStyleProvider,
    IRoomModelProvider roomModelProvider,
    IPetBreedProvider petBreedProvider,
    IPetSpeechProvider petSpeechProvider,
    IAvatarEffectProvider avatarEffects,
    IAchievementCatalog achievements,
    IWordFilter wordFilter,
    PluginManager pluginManager
) : IOperatorCommand<RefreshArguments>
{
    private const string REFRESHED = "refreshed";
    private const string PLUGINS_WAITING = "plugins_waiting";

    public IReadOnlyDictionary<string, string> DefaultTexts { get; } =
        new Dictionary<string, string>
        {
            [REFRESHED] = "Refreshed %0%.",
            [PLUGINS_WAITING] = "Refreshed plugins. These start when the server restarts: %0%.",
        };

    public async ValueTask<CommandResult> ExecuteAsync(
        IOperatorCommandContext ctx,
        RefreshArguments arguments,
        CancellationToken ct
    )
    {
        switch (arguments.Subject)
        {
            case RefreshSubject.Catalog:
                await normalCatalog.ReloadAsync(ct);
                await buildersClubCatalog.ReloadAsync(ct);

                break;
            case RefreshSubject.Texts:
                // Texts are read from the database as they are asked for; this forgets those read.
                textProvider.Invalidate();

                break;
            case RefreshSubject.Furni:
                await furnitureDefinitionProvider.ReloadAsync(ct);

                break;
            case RefreshSubject.Navigator:
                await navigatorProvider.ReloadAsync(ct);

                break;
            case RefreshSubject.Currencies:
                await currencyTypeProvider.ReloadAsync(ct);

                break;
            case RefreshSubject.ChatStyles:
                await chatStyleProvider.ReloadAsync(ct);

                break;
            case RefreshSubject.RoomModels:
                await roomModelProvider.ReloadAsync(ct);

                break;
            case RefreshSubject.PetBreeds:
                await petBreedProvider.ReloadAsync(ct);

                break;
            case RefreshSubject.PetSpeech:
                await petSpeechProvider.ReloadAsync(ct);

                break;
            case RefreshSubject.Effects:
                await avatarEffects.ReloadAsync(ct);

                break;
            case RefreshSubject.Plugins:
                await pluginManager.LoadAllAsync(true, ct);

                if (pluginManager.WaitingForRestart is { Count: > 0 } waiting)
                    return CommandResult.Done(PLUGINS_WAITING, string.Join(", ", waiting));

                break;
            case RefreshSubject.Achievements:
                await achievements.ReloadAsync(ct);
                break;
            case RefreshSubject.Filter:
                await wordFilter.ReloadAsync(ct);

                break;
        }

        return CommandResult.Done(REFRESHED, arguments.Subject.ToString().ToLowerInvariant());
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Admin.Api;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Configuration;
using Turbo.Database.Context;
using Turbo.Database.Entities.Room;
using Turbo.Database.Extensions;
using Turbo.Primitives.Navigator;
using Turbo.Primitives.Navigator.Enums;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Texts;

namespace Turbo.Admin.Rooms;

/// <summary>
/// Rooms as staff look them up: every room, the invisible ones too, by name, owner or id, and one
/// room in detail. Read-only, so it reads the rows (as the navigator does) and takes what is live
/// (loaded, population, who is inside) from the room directory. Nothing here calls a room grain,
/// so looking at a room that is not loaded does not load it.
/// </summary>
public sealed class AdminRoomQueries(
    IDbContextFactory<TurboDbContext> database,
    IGrainFactory grainFactory,
    IOptions<AdminConfig> config,
    TimeProvider timeProvider,
    IHotelTextProvider texts
)
{
    private const string ESCAPE = "\\";

    /// <summary>
    /// The columns the list sorts by. Not by players: who is in a room is in the room directory,
    /// not the rows.
    /// </summary>
    private static readonly ListSorts<RoomEntity> SORTS = new ListSorts<RoomEntity>()
        .Add("active", ListOrder.DESC, x => x.LastActive, x => x.Id)
        .Add("name", ListOrder.ASC, x => x.Name, x => x.Id)
        .Add("owner", ListOrder.ASC, x => x.PlayerEntity.Name, x => x.Id)
        .Add("access", ListOrder.ASC, x => x.DoorMode, x => x.Id);

    public async Task<RoomListResponse> SearchAsync(
        string? text,
        RoomSearchMode mode,
        int page,
        string? sort,
        string? dir,
        CancellationToken ct
    )
    {
        var pageSize = Math.Max(1, config.Value.RoomSearchPageSize);
        var order = SORTS.Resolve(sort, dir);
        var term = (text ?? string.Empty).Trim();

        if (term.Length > config.Value.RoomSearchMaxLength)
            term = term[..config.Value.RoomSearchMaxLength];

        page = Math.Max(1, page);

        var db = await database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var rooms = db.Rooms.AsNoTracking();

        if (term.Length > 0)
        {
            // LIKE, so case is ignored the same way on every database; the text is escaped so a
            // % or _ in it is matched as itself.
            var like = term.Replace(ESCAPE, ESCAPE + ESCAPE, StringComparison.Ordinal)
                .Replace("%", ESCAPE + "%", StringComparison.Ordinal)
                .Replace("_", ESCAPE + "_", StringComparison.Ordinal);

            rooms = mode switch
            {
                RoomSearchMode.Id => int.TryParse(term, out var id)
                    ? rooms.Where(x => x.Id == id)
                    : rooms.Where(x => false),
                RoomSearchMode.OwnerId => int.TryParse(term, out var ownerId)
                    ? rooms.Where(x => x.PlayerEntityId == ownerId)
                    : rooms.Where(x => false),
                RoomSearchMode.Owner => rooms.Where(x =>
                    EF.Functions.Like(x.PlayerEntity.Name, like + "%", ESCAPE)
                ),
                _ => rooms.Where(x => EF.Functions.Like(x.Name, "%" + like + "%", ESCAPE)),
            };
        }

        var total = await rooms.CountAsync(ct).ConfigureAwait(false);
        var rows = await SORTS
            .Apply(rooms, order)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.Name,
                OwnerId = x.PlayerEntityId,
                OwnerName = x.PlayerEntity.Name,
                x.DoorMode,
                x.PlayersMax,
                CategoryName = x.NavigatorFlatCategoryEntity != null
                    ? x.NavigatorFlatCategoryEntity.Name
                    : null,
                x.LastActive,
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var live = await LivePopulationsAsync(ct).ConfigureAwait(false);

        return new RoomListResponse(
            total,
            page,
            pageSize,
            order,
            [
                .. rows.Select(x => new RoomListItem(
                    x.Id,
                    x.Name,
                    x.OwnerId,
                    x.OwnerName,
                    x.DoorMode.ToString(),
                    x.PlayersMax,
                    x.CategoryName,
                    live.ContainsKey(x.Id),
                    live.GetValueOrDefault(x.Id),
                    x.LastActive
                )),
            ]
        );
    }

    /// <summary>One room in detail; null when there is no such room.</summary>
    public async Task<RoomDetailResponse?> GetAsync(
        int roomId,
        PlayerId viewer,
        CancellationToken ct
    )
    {
        var db = await database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var entity = await db
            .Rooms.AsNoTracking()
            .Include(x => x.PlayerEntity)
            .Include(x => x.RoomModelEntity)
            .Include(x => x.NavigatorFlatCategoryEntity)
            .FirstOrDefaultAsync(x => x.Id == roomId, ct)
            .ConfigureAwait(false);

        if (entity is null)
            return null;

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var room = entity.ToSnapshot(
            entity.PlayerEntity.Name,
            entity.RoomModelEntity.Name,
            null,
            now
        );

        var rights = await db
            .RoomRights.AsNoTracking()
            .Where(x => x.RoomEntityId == roomId)
            .OrderBy(x => x.PlayerEntity!.Name)
            .Select(x => new RoomPlayerRef(
                x.PlayerEntityId,
                x.PlayerEntity!.Name,
                x.PlayerEntity.Figure
            ))
            .ToListAsync(ct)
            .ConfigureAwait(false);

        // An expired ban stays as a row until the room tidies it; it no longer bans anyone.
        var bans = await db
            .RoomBans.AsNoTracking()
            .Where(x => x.RoomEntityId == roomId && x.DateExpires > now)
            .OrderBy(x => x.DateExpires)
            .Select(x => new RoomBanItem(
                x.PlayerEntityId,
                x.PlayerEntity.Name,
                x.PlayerEntity.Figure,
                x.DateExpires
            ))
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var directory = grainFactory.GetRoomDirectoryGrain();
        var isLoaded = (await directory.GetActiveRoomIdsAsync(ct).ConfigureAwait(false)).Contains(
            new RoomId(roomId)
        );
        var inside = isLoaded
            ? await NamedAsync(
                    await directory
                        .GetRoomPlayersAsync(new RoomId(roomId), ct)
                        .ConfigureAwait(false),
                    db,
                    ct
                )
                .ConfigureAwait(false)
            : [];

        // Asked only of a loaded room: the panel never loads a room to look at it.
        bool? isMuted = isLoaded
            ? await grainFactory
                .GetRoomGrain(new RoomId(roomId))
                .GetIsRoomMutedAsync(ct)
                .ConfigureAwait(false)
            : null;
        var can = await AdminRoomAbilities
            .ForAsync(grainFactory, viewer, room.OwnerId.Value, ct)
            .ConfigureAwait(false);
        var listed = await PublicCategoriesOf(db, roomId)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

        return new RoomDetailResponse(
            entity.Id,
            room.Name,
            room.Description,
            room.OwnerId.Value,
            room.OwnerName,
            room.WorldType,
            entity.NavigatorCategoryEntityId,
            entity.NavigatorFlatCategoryEntity?.Name,
            listed?.Id,
            listed?.Name,
            [.. room.Tags],
            room.DoorMode.ToString(),
            room.Password.Length > 0,
            room.PlayersMax,
            room.TradeType.ToString(),
            room.AllowPets,
            room.AllowPetsEat,
            // Stored as AllowBlocking, read as walk-through, as the settings dialog does.
            room.AllowBlocking,
            room.ModSettings.WhoCanMute.ToString(),
            room.ModSettings.WhoCanKick.ToString(),
            room.ModSettings.WhoCanBan.ToString(),
            room.ChatProtection.ToString(),
            room.HideWalls,
            room.WallThickness.ToString(),
            room.FloorThickness.ToString(),
            room.LeaveOnDoorTile,
            room.IdleSleepEnabled,
            room.IdleSleepTimeoutSeconds,
            room.IdleAutokickEnabled,
            room.IdleAutokickTimeoutSeconds,
            room.MuteAllPets,
            room.StaffPick,
            room.HiddenByBc,
            room.Score,
            entity.CreatedAt,
            entity.LastActive,
            isLoaded,
            isMuted,
            inside,
            rights,
            bans,
            can
        );
    }

    /// <summary>The room's owner, or null when there is no such room.</summary>
    public async Task<int?> GetOwnerIdAsync(int roomId, CancellationToken ct)
    {
        var db = await database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        return await db
            .Rooms.AsNoTracking()
            .Where(x => x.Id == roomId)
            .Select(x => (int?)x.PlayerEntityId)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);
    }

    /// <summary>Whether the player still holds rights in the room, as saved.</summary>
    public async Task<bool> HasRightsAsync(int roomId, int playerId, CancellationToken ct)
    {
        var db = await database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        return await db
            .RoomRights.AsNoTracking()
            .AnyAsync(x => x.RoomEntityId == roomId && x.PlayerEntityId == playerId, ct)
            .ConfigureAwait(false);
    }

    /// <summary>Whether the room is loaded: what the actions on the people inside it need.</summary>
    public async Task<bool> IsLoadedAsync(int roomId, CancellationToken ct) =>
        (
            await grainFactory
                .GetRoomDirectoryGrain()
                .GetActiveRoomIdsAsync(ct)
                .ConfigureAwait(false)
        ).Contains(new RoomId(roomId));

    /// <summary>Every room category a room may be put in, in the navigator's order.</summary>
    public async Task<IReadOnlyList<RoomCategoryItem>> GetCategoriesAsync(CancellationToken ct)
    {
        var db = await database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        return await db
            .NavigatorFlatCategories.AsNoTracking()
            .OrderBy(x => x.OrderNum)
            .ThenBy(x => x.Name)
            .Select(x => new RoomCategoryItem(x.Id, x.Name, x.Visible, x.StaffOnly))
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Every Public tab category staff put rooms in, in the tab's order. The staff picks block is
    /// not one: it lists the rooms with the staff pick switch on.
    /// </summary>
    public async Task<IReadOnlyList<RoomCategoryItem>> GetPublicCategoriesAsync(
        CancellationToken ct
    )
    {
        var db = await database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        return await db
            .NavigatorPublicCategories.AsNoTracking()
            .Where(x => x.Kind == NavigatorPublicCategoryKind.Manual)
            .OrderBy(x => x.OrderNum)
            .ThenBy(x => x.Id)
            .Select(x => new RoomCategoryItem(x.Id, x.Name, x.Visible, false))
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// The categories a room may be put in, by navigator tab, each tab named as the hotel's texts
    /// name it: the room categories, then the Public tab's when <paramref name="withPublic"/> (the
    /// viewer may change the Public tab), even when it has none.
    /// </summary>
    public async Task<IReadOnlyList<RoomCategoryGroup>> GetCategoryGroupsAsync(
        bool withPublic,
        CancellationToken ct
    )
    {
        var names = await texts
            .GetTextsAsync(
                [
                    TabKey(NavigatorSearchCodes.HOTEL_VIEW),
                    TabKey(NavigatorSearchCodes.OFFICIAL_VIEW),
                ],
                ct
            )
            .ConfigureAwait(false);
        var groups = new List<RoomCategoryGroup>
        {
            new(
                TabName(names, NavigatorSearchCodes.HOTEL_VIEW),
                false,
                await GetCategoriesAsync(ct).ConfigureAwait(false)
            ),
        };

        if (withPublic)
            groups.Add(
                new(
                    TabName(names, NavigatorSearchCodes.OFFICIAL_VIEW),
                    true,
                    await GetPublicCategoriesAsync(ct).ConfigureAwait(false)
                )
            );

        return groups;
    }

    /// <summary>
    /// The Public tab categories staff put the room in, in the tab's order: the first is the one
    /// its page shows it in.
    /// </summary>
    public async Task<IReadOnlyList<RoomCategoryItem>> GetPublicCategoriesOfAsync(
        int roomId,
        CancellationToken ct
    )
    {
        var db = await database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        return await PublicCategoriesOf(db, roomId).ToListAsync(ct).ConfigureAwait(false);
    }

    private static IQueryable<RoomCategoryItem> PublicCategoriesOf(TurboDbContext db, int roomId) =>
        db
            .NavigatorPublicRooms.AsNoTracking()
            .Where(x =>
                x.RoomEntityId == roomId
                && x.CategoryEntity.Kind == NavigatorPublicCategoryKind.Manual
            )
            .OrderBy(x => x.CategoryEntity.OrderNum)
            .ThenBy(x => x.CategoryEntityId)
            .Select(x => new RoomCategoryItem(
                x.CategoryEntityId,
                x.CategoryEntity.Name,
                x.CategoryEntity.Visible,
                false
            ));

    /// <summary>A navigator tab's name in the hotel's texts, as the client titles the tab.</summary>
    private static string TabKey(string searchCode) => $"navigator.toplevelview.{searchCode}";

    private static string TabName(HotelTexts names, string searchCode) =>
        names.TryGetText(TabKey(searchCode), out var name) ? name : searchCode;

    /// <summary>The population of every loaded room, by room id.</summary>
    private async Task<Dictionary<int, int>> LivePopulationsAsync(CancellationToken ct)
    {
        var listing = await grainFactory
            .GetRoomDirectoryGrain()
            .GetListingViewAsync(Guid.Empty, 0, includeActiveRooms: true, ct)
            .ConfigureAwait(false);

        return listing.ActiveRooms.ToDictionary(x => x.RoomId.Value, x => x.Population);
    }

    private async Task<List<RoomPlayerRef>> NamedAsync(
        IReadOnlyCollection<PlayerId> players,
        TurboDbContext db,
        CancellationToken ct
    )
    {
        if (players.Count == 0)
            return [];

        var names = await grainFactory
            .GetPlayerDirectoryGrain()
            .GetPlayerNamesAsync([.. players], ct)
            .ConfigureAwait(false);

        // The figures as last saved: what the panel draws them by.
        var ids = players.Select(x => x.Value).ToList();
        var figures = await db
            .Players.AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .Select(x => new { x.Id, x.Figure })
            .ToDictionaryAsync(x => x.Id, x => x.Figure, ct)
            .ConfigureAwait(false);

        return
        [
            .. players
                .Select(x => new RoomPlayerRef(
                    x.Value,
                    names.TryGetValue(x, out var name) ? name : x.ToString(),
                    figures.GetValueOrDefault(x.Value, "")
                ))
                .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase),
        ];
    }
}

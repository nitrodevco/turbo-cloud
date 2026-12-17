using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Database.Context;
using Turbo.Database.Entities.Bots;
using Turbo.Database.Entities.Pets;
using Turbo.Database.Movements;
using Turbo.Primitives.Bots;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Movements.Enums;
using Turbo.Primitives.Pets;
using Turbo.Primitives.Pets.Providers;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Copies;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Texts;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Grains.Modules;

namespace Turbo.Rooms.Copies;

/// <summary>
/// Makes a copy's bots and pets in the new room, each with the movement that records it, in the
/// caller's transaction. They are the owner's, as the furni are, and go home with a pickup.
/// </summary>
internal sealed class RoomCopyUnits(
    IPetBreedProvider breeds,
    IAssetMovementRecorder movements,
    BotConfig botConfig,
    PetConfig petConfig
)
{
    /// <summary>A pet's figure text: type, palette, colour, then the count of its custom parts and the parts.</summary>
    private const int FIGURE_FIELD_COUNT = 3;

    private readonly record struct PetLook(
        int TypeId,
        int PaletteId,
        string Color,
        ImmutableArray<int> CustomParts
    );

    public static IReadOnlyList<RoomCopyBot> Bots(
        IReadOnlyList<RoomCopyBot> bots,
        RoomCopyFloorPlan floorPlan,
        RoomCopyNotes notes
    )
    {
        List<RoomCopyBot> kept = [];

        foreach (var bot in bots)
        {
            if (!floorPlan.Holds(bot.X, bot.Y))
            {
                notes.Add("Bots and pets outside the floor plan are left out");

                continue;
            }

            if (bot.Chat is null)
                notes.Add("Bots whose chat lines were not told come silent");

            kept.Add(bot);
        }

        return kept;
    }

    public static IReadOnlyList<RoomCopyPet> Pets(
        IReadOnlyList<RoomCopyPet> pets,
        RoomCopyFloorPlan floorPlan,
        RoomCopyNotes notes
    )
    {
        List<RoomCopyPet> kept = [];

        foreach (var pet in pets)
        {
            if (!floorPlan.Holds(pet.X, pet.Y))
                notes.Add("Bots and pets outside the floor plan are left out");
            else if (LookOf(pet) is null)
                notes.Add("Pets whose figure does not read are left out");
            else
                kept.Add(pet);
        }

        return kept;
    }

    /// <summary>A bot of this hotel as a room copy writes it, its chat setup as its editor is sent it.</summary>
    public static RoomCopyBot Describe(BotEntity bot) =>
        new()
        {
            Name = bot.Name,
            Motto = bot.Motto,
            Figure = bot.Figure,
            Gender = bot.Gender.ToLegacyString(),
            X = bot.X,
            Y = bot.Y,
            Z = bot.Z,
            Rotation = (int)bot.Rotation,
            Dance = (int)bot.DanceType,
            Chat = BotChatterConfig.Compose(
                bot.ChatText ?? string.Empty,
                bot.AutoChat,
                bot.ChatDelaySeconds,
                bot.MixSentences
            ),
        };

    /// <summary>A pet of this hotel as a room copy writes it.</summary>
    public static RoomCopyPet Describe(PetEntity pet) =>
        new()
        {
            Name = pet.Name,
            Figure = PetFigure.ToFigureString(
                new()
                {
                    TypeId = pet.TypeId,
                    PaletteId = pet.PaletteId,
                    Color = pet.Color,
                    BreedId = pet.BreedId,
                    CustomParts = PetFigure.ParseCustomParts(pet.CustomParts),
                }
            ),
            X = pet.X,
            Y = pet.Y,
            Z = pet.Z,
            Rotation = (int)pet.Rotation,
            Saddle = pet.HasSaddle,
            Level = pet.Level,
            Experience = pet.Experience,
            Energy = pet.Energy,
            Happiness = pet.Nutrition,
            Respect = pet.Respect,
            Rarity = pet.RarityLevel,
            Breed = pet.BreedId,
        };

    public async Task CreateAsync(
        TurboDbContext dbCtx,
        RoomCopyDraft draft,
        PlayerId owner,
        RoomId roomId,
        MovementCause cause,
        DateTime now,
        CancellationToken ct
    )
    {
        List<BotEntity> bots = [.. draft.Bots.Select(x => BotOf(x, owner, roomId))];
        List<PetEntity> pets = [];

        foreach (var pet in draft.Pets)
        {
            if (LookOf(pet) is { } look)
                pets.Add(PetOf(pet, look, owner, roomId, now));
        }

        if (bots.Count + pets.Count == 0)
            return;

        dbCtx.Bots.AddRange(bots);
        dbCtx.Pets.AddRange(pets);

        // The movements name the rows, so the rows come first.
        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

        var index = 0;
        var room = UnitMovements.InRoom(owner.Value, roomId.Value);

        movements.Record(
            dbCtx,
            [
                .. bots.Select(x =>
                    UnitMovements.Of(
                        cause,
                        index++,
                        AssetKind.Bot,
                        x.Id,
                        0,
                        AssetPlace.Nowhere,
                        room,
                        now
                    )
                ),
                .. pets.Select(x =>
                    UnitMovements.Of(
                        cause,
                        index++,
                        AssetKind.Pet,
                        x.Id,
                        x.TypeId,
                        AssetPlace.Nowhere,
                        room,
                        now
                    )
                ),
            ]
        );
    }

    private BotEntity BotOf(RoomCopyBot bot, PlayerId owner, RoomId roomId)
    {
        BotChatterConfig.TryParse(
            bot.Chat,
            out var text,
            out var autoChat,
            out var delay,
            out var mixSentences
        );

        var chat = ClientText.Truncate(
            string.Join('\n', BotChatLines.Split(text).Take(botConfig.MaxChatLines)),
            Math.Min(botConfig.ChatTextMaxLength, BotEntity.CHAT_TEXT_MAX_LENGTH)
        );

        return new()
        {
            PlayerEntityId = owner.Value,
            RoomEntityId = roomId.Value,
            Name = NameOf(bot.Name, "Bot", BotEntity.NAME_MAX_LENGTH),
            Motto = ClientText.Truncate(bot.Motto, BotEntity.MOTTO_MAX_LENGTH),
            Figure = ClientText.Truncate(bot.Figure, BotEntity.FIGURE_MAX_LENGTH),
            Gender = AvatarGenderTypeExtensions.FromLegacyString(bot.Gender ?? string.Empty),
            X = bot.X,
            Y = bot.Y,
            Z = bot.Z,
            Rotation = RoomMapModule.ReadRotation(bot.Rotation, Rotation.North),
            ChatText = chat.Length == 0 ? null : chat,
            AutoChat = autoChat,
            ChatDelaySeconds = Math.Clamp(
                delay,
                botConfig.ChatDelayMinSeconds,
                botConfig.ChatDelayMaxSeconds
            ),
            MixSentences = mixSentences,
            DanceType = Enum.IsDefined((AvatarDanceType)bot.Dance)
                ? (AvatarDanceType)bot.Dance
                : AvatarDanceType.None,
        };
    }

    private PetEntity PetOf(
        RoomCopyPet pet,
        PetLook look,
        PlayerId owner,
        RoomId roomId,
        DateTime now
    )
    {
        var breed = breeds.TryGetPalette(look.TypeId, look.PaletteId);
        var maxLevel = PetTypes.IsMonsterplant(look.TypeId)
            ? petConfig.MonsterplantMaxLevel
            : petConfig.MaxLevel;
        var parts = PetFigure.SerializeCustomParts(look.CustomParts);

        return new()
        {
            PlayerEntityId = owner.Value,
            RoomEntityId = roomId.Value,
            Name = NameOf(pet.Name, "Pet", PetEntity.NAME_MAX_LENGTH),
            TypeId = look.TypeId,
            PaletteId = look.PaletteId,
            BreedId = pet.Breed ?? breed?.BreedId ?? look.PaletteId,
            Color = look.Color,
            CustomParts = parts.Length is > 0 and <= PetEntity.CUSTOM_PARTS_MAX_LENGTH
                ? parts
                : null,
            Level = Math.Clamp(pet.Level ?? 1, 1, maxLevel),
            Experience = Math.Max(0, pet.Experience ?? 0),
            Energy = Math.Clamp(pet.Energy ?? petConfig.MaxEnergy, 0, petConfig.MaxEnergy),
            Nutrition = Math.Clamp(
                pet.Happiness ?? petConfig.MaxNutrition,
                0,
                petConfig.MaxNutrition
            ),
            Respect = Math.Max(0, pet.Respect ?? 0),
            RarityLevel = pet.Rarity is >= 0 and var rarity ? rarity : breed?.RarityLevel ?? 0,
            HasSaddle = pet.Saddle,
            X = pet.X,
            Y = pet.Y,
            Z = pet.Z,
            Rotation = RoomMapModule.ReadRotation(pet.Rotation, Rotation.North),
            WateredAt = now,
        };
    }

    private static PetLook? LookOf(RoomCopyPet pet)
    {
        var fields = (pet.Figure ?? string.Empty).Split(
            PetFigure.SEPARATOR,
            StringSplitOptions.RemoveEmptyEntries
        );

        if (
            fields.Length < FIGURE_FIELD_COUNT
            || !TryReadNumber(fields[0], out var type)
            || !TryReadNumber(fields[1], out var palette)
        )
            return null;

        // The count before the parts goes: what is stored is the parts alone.
        var parts = PetFigure.ParseCustomParts(
            string.Join(PetFigure.SEPARATOR, fields.Skip(FIGURE_FIELD_COUNT + 1))
        );

        return new(
            type,
            palette,
            PetFigure.IsValidColor(fields[2])
                ? fields[2].ToUpperInvariant()
                : PetFigure.DEFAULT_COLOR,
            parts
        );
    }

    private static bool TryReadNumber(string field, out int number) =>
        int.TryParse(field, NumberStyles.None, CultureInfo.InvariantCulture, out number);

    private static string NameOf(string? name, string standard, int maxLength) =>
        ClientText.Truncate(name, maxLength) is { Length: > 0 } kept ? kept : standard;
}

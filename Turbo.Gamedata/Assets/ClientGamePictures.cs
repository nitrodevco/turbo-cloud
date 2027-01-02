using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;
using Turbo.Gamedata.Variables;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Catalog;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Gamedata;

namespace Turbo.Gamedata.Assets;

/// <summary>
/// The image library's pictures the client names after what the hotel has: its achievements'
/// categories, quests and their campaigns, daily tasks, group badge parts, wallpapers, floors and
/// landscapes for sale, built-in starter rooms and Habbicons. Each is a path under the library
/// (<see cref="ImageLibraryPaths"/>), named as the client's code names it.
/// </summary>
internal static class ClientGamePictures
{
    /// <summary>The release of the Habbicons' sheets the client loads, an external variable.</summary>
    public const string HABBICONS_HASH = "habbicons.hash";

    private const string SEASONAL_PREFIX = "seasonalQuestCalendar.campaignPrefix";
    private const string STARTER_ROOM_TYPES = "new.user.flow.roomTypes";

    /// <summary>The rooms the client offers a new player when <see cref="STARTER_ROOM_TYPES"/> names none (<c>OnboardingRoomPickerView</c>).</summary>
    private const string DEFAULT_ROOM_TYPES = "10,11,12";

    /// <summary>
    /// The quests the client draws in frames, by their localization code: <c>_a</c> on their own
    /// picture, <c>_a</c> to <c>_d</c> while it prompts (<c>questCommands.ts</c>,
    /// <c>QuestTrackerView</c>).
    /// </summary>
    private static readonly IReadOnlySet<string> PROMPTING = new HashSet<string>(
        StringComparer.Ordinal
    )
    {
        "MOVEITEM",
        "ENTEROTHERSROOM",
        "CHANGEFIGURE",
        "FINDLIFEGUARDTOWER",
        "SCRATCHAPET",
    };

    private static readonly IReadOnlyList<string> PROMPT_FRAMES = ["_a", "_b", "_c", "_d"];

    /// <summary>
    /// Every such picture for the hotel's rows and <paramref name="variables"/> (each as it is kept,
    /// as JSON). <paramref name="habbiconsHash"/> is the release Habbo's own client loads now: the
    /// hotel then has its sheets before it takes that variable over.
    /// </summary>
    public static async Task<List<string>> ShownAsync(
        TurboDbContext dbCtx,
        IReadOnlyDictionary<string, string> variables,
        string? habbiconsHash,
        CancellationToken ct
    )
    {
        var achievements = await dbCtx
            .AchievementDefinitions.AsNoTracking()
            .Select(x => x.DefinitionJson)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var campaigns = await dbCtx
            .QuestCampaigns.AsNoTracking()
            .Select(x => x.Code)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var quests = await dbCtx
            .Quests.AsNoTracking()
            .Select(x => new
            {
                Campaign = x.Campaign!.Code,
                x.LocalizationCode,
                x.ImageVersion,
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var tasks = await dbCtx
            .DailyTaskDefinitions.AsNoTracking()
            .Select(x => new { x.Code, x.ImageVersion })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var parts = await dbCtx
            .GuildBadgeParts.AsNoTracking()
            .Select(x => new { x.FileName, x.MaskFileName })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var walls = await dbCtx
            .CatalogProducts.AsNoTracking()
            .Where(x =>
                x.ExtraParam != null
                && (
                    x.FurnitureDefinition!.FurniCategory == FurnitureCategory.WallPaper
                    || x.FurnitureDefinition!.FurniCategory == FurnitureCategory.Floor
                    || x.FurnitureDefinition!.FurniCategory == FurnitureCategory.Landscape
                )
            )
            .Select(x => new { x.FurnitureDefinition!.FurniCategory, x.ExtraParam })
            .Distinct()
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var seasonal = TextOf(SEASONAL_PREFIX);
        var rooms = TextOf(STARTER_ROOM_TYPES) is { Length: > 0 } types
            ? types
            : DEFAULT_ROOM_TYPES;

        return
        [
            .. achievements
                .Select(CategoryOf)
                .OfType<string>()
                .Distinct(StringComparer.Ordinal)
                .SelectMany(Category),
            .. campaigns.Select(x => Campaign(x, seasonal)),
            .. quests.SelectMany(x => Quest(x.Campaign, x.LocalizationCode, x.ImageVersion)),
            .. tasks.Select(x => $"{ImageLibraryPaths.DAILY_TASKS}{x.Code}{x.ImageVersion}.png"),
            .. parts
                .SelectMany(x => new[] { x.FileName, x.MaskFileName })
                .Select(BadgePart)
                .OfType<string>(),
            .. walls
                .Select(x => WallProductPictures.FileOf(x.FurniCategory, x.ExtraParam))
                .OfType<string>()
                .Select(x => ImageLibraryPaths.CATALOGUE + x),
            .. rooms
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(x => $"nux/nux_room_{x}_round.png"),
            .. new[] { TextOf(HABBICONS_HASH), habbiconsHash?.Trim() ?? "" }
                .Where(x => x.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .SelectMany(Habbicons),
        ];

        string TextOf(string key) =>
            ExternalVariablesFile.TextOf(variables.GetValueOrDefault(key)).Trim();
    }

    /// <summary>The sheets of a release of the Habbicons: what each is, and the two pictures they are cut from.</summary>
    internal static IEnumerable<string> Habbicons(string hash) =>
        new[]
        {
            "habbicons.json",
            "habbicons_spritesheet.png",
            "collection_icons_spritesheet.png",
        }.Select(x => $"{ImageLibraryPaths.HABBICONS}{hash}/{x}");

    /// <summary>A category's picture in the list and in its header (<c>AchievementCategoryEntry</c>, <c>AchievementsView</c>).</summary>
    private static IEnumerable<string> Category(string code) =>
        [
            $"{ImageLibraryPaths.QUESTS}ach_category_{code}.png",
            $"{ImageLibraryPaths.QUESTS}achicon_{code}.png",
        ];

    /// <summary>A campaign's picture; those of the seasonal calendar share one.</summary>
    private static string Campaign(string code, string seasonal) =>
        seasonal.Length > 0 && code.StartsWith(seasonal, StringComparison.Ordinal)
            ? $"{ImageLibraryPaths.QUESTS}{seasonal}_campaign_icon.png"
            : $"{ImageLibraryPaths.QUESTS}{code}.png";

    private static IEnumerable<string> Quest(string campaign, string code, string version) =>
        (PROMPTING.Contains(code) ? PROMPT_FRAMES : [""]).Select(frame =>
            $"{ImageLibraryPaths.QUESTS}{$"{campaign}_{code}{version}{frame}".ToLowerInvariant()}.png"
        );

    /// <summary>A badge part's picture or mask; null for a part that has none.</summary>
    private static string? BadgePart(string file) =>
        file.Trim()
            .Replace(".gif", "", StringComparison.Ordinal)
            .Replace(".png", "", StringComparison.Ordinal)
            is { Length: > 0 } name
            ? $"{ImageLibraryPaths.BADGE_PARTS}badgepart_{name}.png"
            : null;

    /// <summary>
    /// The category an achievement's definition puts it in; null when its text names none or is no
    /// JSON, which the achievements themselves tell of when they load it.
    /// </summary>
    private static string? CategoryOf(string definition)
    {
        try
        {
            using var json = JsonDocument.Parse(definition);

            return
                json.RootElement.ValueKind == JsonValueKind.Object
                && json.RootElement.TryGetProperty(
                    nameof(AchievementDefinition.Category),
                    out var category
                )
                && category.ValueKind == JsonValueKind.String
                ? category.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Furniture.StuffData;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Rooms.Copies;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Snapshots.Furniture;
using Turbo.Primitives.Sound;
using Turbo.Primitives.WiredTrading;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.WiredTrading;
using Turbo.Rooms.Object.Logic.Furniture.Wall;

namespace Turbo.Rooms.Copies;

/// <summary>
/// A copied furni's state as this hotel keeps it: the sections of its extra data that name no
/// other furni. What a client is sent of a furni is mostly what the room stores of it, so most are
/// written as they came; the rest (a chest's contents, a group's badge, a song's id) stand for
/// something only the other hotel has.
/// </summary>
internal static class RoomCopyFurniState
{
    private const string NO_STATE = "0";

    /// <summary>The key a furni whose state is a map keeps the state it draws under.</summary>
    private const string STATE_KEY = "state";

    /// <summary>The map keys a chest is sent that follow from what is in it and how far it was upgraded.</summary>
    private static readonly string[] CHEST_CONTENT_KEYS =
    [
        WiredChestData.CONTENTS_COUNT,
        WiredChestData.VISUALS,
        WiredChestData.CAPACITY,
        WiredChestData.CAPACITY_LEVEL,
        STATE_KEY,
    ];

    /// <summary>Whether a logic is a wired box's: those are named as their furni, and have an editor.</summary>
    public static bool IsWiredBox(string logic) =>
        logic.StartsWith("wf_", StringComparison.Ordinal)
        && logic
            is not (
                FurnitureWiredLinkLogic.CLASSNAME
                or TeleportFurniture.ROOM_LINKER_CLASSNAME
                or FurnitureLabelLogic.LOGIC_NAME
            );

    public static JsonObject OfFloor(
        RoomCopyFloorItem item,
        string logic,
        WiredConfig config,
        RoomCopyNotes notes
    )
    {
        var sections = new JsonObject();

        if (item.Data is { } data && Stuff(data, logic, notes) is { } stuff)
            sections[ExtraDataSectionType.STUFF] = stuff;

        if (item.Data is { LimitedNumber: > 0 })
            notes.Add("Limited edition furni come without their number");

        if (item.Label is { } label)
            sections[FurnitureLabelData.SECTION] = FurnitureExtraDataSections.ToNode(
                Label(label, config.FurnitureLabelMaxLength)
            );

        return sections;
    }

    public static JsonObject OfWall(RoomCopyWallItem item, string logic, RoomCopyNotes notes)
    {
        var sections = new JsonObject();
        var state = item.State;

        switch (logic)
        {
            case FurnitureDimmerLogic.LOGIC_NAME:
                state = DimmerStates.TryParse(state, out var on, out var current)
                    ? DimmerStates.Compose(on, current)
                    : null;

                if (item.Presets is { Count: > 0 } presets)
                    sections[DimmerPresetSnapshot.SECTION] = FurnitureExtraDataSections.ToNode(
                        presets
                            .Where(x => x.Id is >= 1 and <= DimmerStates.PRESET_COUNT)
                            .Select(Preset)
                            .ToList()
                    );
                else
                    notes.Add("Moodlights whose presets were not told come with the standard ones");

                break;
            case FurnitureStickieLogic.LOGIC_NAME:
                if (item.Sticky is null)
                    notes.Add("Post-its whose note was not told come blank");

                var color = item.Sticky?.Color ?? StickieColors.Split(state ?? string.Empty).Color;

                state = StickieColors.Compose(
                    StickieColors.IsValid(color) ? color.ToUpperInvariant() : StickieColors.DEFAULT,
                    item.Sticky?.Text ?? string.Empty
                );
                break;
        }

        if (!string.IsNullOrEmpty(state))
            sections[ExtraDataSectionType.STUFF] = Data(state);

        return sections;
    }

    /// <summary>The state a furni stood in, as a number.</summary>
    public static int StateOf(string? state) =>
        int.TryParse(state, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? number
            : 0;

    /// <inheritdoc cref="StateOf(string?)"/>
    public static int StateOf(RoomCopyStuffData? data) => StateOf(TextOf(data));

    /// <summary>The state a furni draws, as the text a wall furni is sent it as, whatever shape it is kept in.</summary>
    public static string? TextOf(RoomCopyStuffData? data) =>
        data?.Kind switch
        {
            null => null,
            RoomCopyStuffKind.Map => data.Map.GetValueOrDefault(STATE_KEY),
            RoomCopyStuffKind.Strings => data.Strings.FirstOrDefault(),
            RoomCopyStuffKind.Numbers => data
                .Numbers.FirstOrDefault()
                .ToString(CultureInfo.InvariantCulture),
            _ => data.Value,
        };

    private static JsonObject? Stuff(RoomCopyStuffData data, string logic, RoomCopyNotes notes)
    {
        // A wired box's state is only its last flash, which the room never stores.
        if (IsWiredBox(logic))
            return null;

        if (TeleportFurniture.IsTeleport(logic))
            return Data(NO_STATE);

        if (GuildFurnitureLogicNames.IsGuildFurniture(logic))
        {
            notes.Add("Group furni belong to no group here");

            return Data(
                Array(GuildFurnitureData.Compose(data.Strings.FirstOrDefault() ?? NO_STATE, 0))
            );
        }

        if (logic == SongDisks.LOGIC)
        {
            notes.Add("Music discs come without their song: songs have other ids here");

            return Data(NO_STATE);
        }

        if (
            logic
            is FurnitureWiredFurniChestLogic.LOGIC_NAME
                or FurnitureWiredCoinsChestLogic.LOGIC_NAME
        )
        {
            notes.Add("Wired chests come empty, at the size of a new one");

            return Data(Map(data.Map.Where(x => !CHEST_CONTENT_KEYS.Contains(x.Key))));
        }

        switch (data.Kind)
        {
            case RoomCopyStuffKind.Legacy:
                return string.IsNullOrEmpty(data.Value) ? null : Data(data.Value);
            case RoomCopyStuffKind.Map:
                return Data(Map(data.Map));
            case RoomCopyStuffKind.Strings:
                return Data(Array(data.Strings));
            case RoomCopyStuffKind.Numbers:
                return Data(new JsonArray([.. data.Numbers.Select(x => JsonValue.Create(x))]));
            case RoomCopyStuffKind.Vote:
            {
                var vote = Data(data.Value ?? NO_STATE);

                vote[nameof(IVoteStuffData.Result)] = data.Result;

                return vote;
            }
            case RoomCopyStuffKind.Crackable:
            {
                var crackable = Data(data.Value ?? NO_STATE);

                crackable[nameof(ICrackableStuffData.Hits)] = data.Hits;
                crackable[nameof(ICrackableStuffData.Target)] = data.Target;

                return crackable;
            }
            case RoomCopyStuffKind.Highscore:
            {
                notes.Add("Highscore boards come without their scores");

                var board = Data(data.Value ?? NO_STATE);

                if (Enum.IsDefined((HighscoreScoreType)data.ScoreType))
                    board[nameof(IHighscoreStuffData.ScoreType)] = data.ScoreType;

                if (Enum.IsDefined((HighscoreClearType)data.ClearType))
                    board[nameof(IHighscoreStuffData.ClearType)] = data.ClearType;

                return board;
            }
            default:
                return null;
        }
    }

    private static JsonObject Data(JsonNode? data) => new() { [nameof(IMapStuffData.Data)] = data };

    private static JsonObject Map(IEnumerable<KeyValuePair<string, string?>> map) =>
        new(
            map.Select(x =>
                KeyValuePair.Create<string, JsonNode?>(
                    x.Key,
                    JsonValue.Create(x.Value ?? string.Empty)
                )
            )
        );

    private static JsonArray Array(IEnumerable<string?> values) =>
        new([.. values.Select(x => JsonValue.Create(x ?? string.Empty))]);

    private static FurnitureLabelData Label(RoomCopyLabel label, int maxLength)
    {
        var visibility = Enum.IsDefined((FurnitureLabelVisibilityType)label.Visibility)
            ? (FurnitureLabelVisibilityType)label.Visibility
            : FurnitureLabelVisibilityType.WiredInspectors;
        var text = label.Text ?? string.Empty;

        return new()
        {
            Text = text.Length > maxLength ? text[..maxLength] : text,
            BubbleColor = FurnitureLabelData.COLORS.Contains(label.Color)
                ? label.Color
                : FurnitureLabelData.DEFAULT_COLOR,
            Visibility = visibility,
            AlwaysOpen = label.AlwaysOpen && visibility == FurnitureLabelVisibilityType.Everyone,
        };
    }

    private static DimmerPresetSnapshot Preset(RoomCopyDimmerPreset preset)
    {
        var color = preset.Color?.Trim().ToUpperInvariant() ?? string.Empty;

        return new()
        {
            Id = preset.Id,
            Type =
                preset.Type == DimmerStates.EFFECT_BACKGROUND
                    ? DimmerStates.EFFECT_BACKGROUND
                    : DimmerStates.EFFECT_ROOM,
            Color = DimmerStates.IsValidColor(color) ? color : DimmerStates.DEFAULT_COLOR,
            Brightness = Math.Clamp(
                preset.Brightness,
                DimmerStates.MIN_BRIGHTNESS,
                DimmerStates.MAX_BRIGHTNESS
            ),
            KeepFurnitureLights = preset.KeepFurniLights,
        };
    }
}

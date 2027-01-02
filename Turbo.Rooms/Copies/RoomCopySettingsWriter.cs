using System;
using Turbo.Database.Entities.Room;
using Turbo.Primitives.Moderation;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Copies;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Grains;
using Turbo.Rooms.Providers;

namespace Turbo.Rooms.Copies;

/// <summary>
/// Gives a new room the look and settings of the copy, each held to what the room's own settings
/// window lets an owner save, and writes those of a room into a copy. What a copy does not say stays
/// as a new room has it.
/// </summary>
internal static class RoomCopySettingsWriter
{
    private const WiredPermissionFlags WIRED_MODIFY_FLAGS =
        WiredPermissionFlags.Rights
        | WiredPermissionFlags.GroupMembers
        | WiredPermissionFlags.GroupAdmins;

    /// <summary>The settings that come out different from the copy's.</summary>
    public static void Note(RoomCopyRoom room, RoomCopyNotes notes)
    {
        if ((RoomDoorModeType)room.DoorMode == RoomDoorModeType.Password)
            notes.Add("The room had a password, which is not told: it gets a doorbell instead");

        if (!string.IsNullOrEmpty(room.GroupName))
            notes.Add("The room belonged to a group; here it belongs to none");

        if (room.Settings is null)
            notes.Add(
                "The settings only the room's owner is sent are not in the copy and stay standard"
            );
    }

    public static void Write(
        RoomEntity entity,
        RoomCopyDraft draft,
        RoomConfig config,
        IWordFilter wordFilter
    )
    {
        var (room, model, paint) = (draft.Room, draft.Model, draft.Paint);

        entity.DoorMode = DoorMode(room.DoorMode);
        entity.AllowPets = room.AllowPets;
        entity.MuteType = Or(room.WhoCanMute, entity.MuteType);
        entity.KickType = Or(room.WhoCanKick, entity.KickType);
        entity.BanType = Or(room.WhoCanBan, entity.BanType);
        entity.ChatFloodType = Or(room.ChatFlood, entity.ChatFloodType);

        var tags = RoomTags.Join(
            wordFilter.FilterTags(
                RoomTags.Normalize(room.Tags, config.RoomTagsMax, config.RoomTagMaxLength)
            )
        );

        entity.Tags = tags.Length is > 0 and <= RoomEntity.TAGS_MAX_LENGTH ? tags : null;

        if (room.Settings is { } settings)
        {
            entity.AllowPetsEat = settings.AllowPetsEat;
            entity.AllowBlocking = settings.AllowWalkThrough;
            entity.LeaveOnDoorTile = settings.LeaveOnDoorTile;
            entity.MuteAllPets = settings.MuteAllPets;
            entity.IdleSleepEnabled = settings.IdleSleep;
            entity.IdleSleepTimeoutSeconds = RoomGrain.ClampTimeout(
                settings.IdleSleepSeconds,
                settings.IdleSleep,
                config.RoomIdleSleepTimeoutMinSeconds,
                config.RoomIdleSleepTimeoutMaxSeconds
            );
            entity.IdleAutokickEnabled = settings.IdleKick;
            entity.IdleAutokickTimeoutSeconds = RoomGrain.ClampTimeout(
                settings.IdleKickSeconds,
                settings.IdleKick,
                config.RoomIdleAutokickTimeoutMinSeconds,
                config.RoomIdleAutokickTimeoutMaxSeconds
            );
        }

        if (room.Wired is { } wired)
        {
            entity.WiredModifyPermissionMask =
                (WiredPermissionFlags)wired.ModifyMask & WIRED_MODIFY_FLAGS;
            entity.WiredReadPermissionMask =
                (WiredPermissionFlags)wired.ReadMask
                & (WIRED_MODIFY_FLAGS | WiredPermissionFlags.Everyone);
            entity.WiredTimezone = wired.Timezone
                is { Length: > 0 and <= RoomEntity.WIRED_TIMEZONE_MAX_LENGTH } timezone
                ? timezone
                : RoomEntity.DEFAULT_WIRED_TIMEZONE;
        }

        entity.HideWalls = model.HideWalls;
        entity.WallHeight = Math.Clamp(model.WallHeight, -1, config.FloorPlanMaxWallHeight);
        entity.ThicknessWall = Or(model.WallThickness, entity.ThicknessWall);
        entity.ThicknessFloor = Or(model.FloorThickness, entity.ThicknessFloor);
        entity.PaintFloor = Painted(paint.Floor, entity.PaintFloor);
        entity.PaintWall = Painted(paint.Wallpaper, entity.PaintWall);
        entity.PaintLandscape = Painted(paint.Landscape, entity.PaintLandscape);
    }

    /// <summary>
    /// The card and settings of a room of this hotel, as a room copy writes them. Its password is
    /// never written, nor its owner's name when the room does not show it.
    /// </summary>
    public static RoomCopyRoom Describe(RoomEntity room, string? groupName) =>
        new()
        {
            Name = room.Name,
            Description = room.Description,
            OwnerName = room.HideOwner ? null : room.PlayerEntity.Name,
            GroupName = groupName,
            CategoryName = room.NavigatorFlatCategoryEntity?.Name,
            DoorMode = (int)room.DoorMode,
            MaxUsers = room.PlayersMax,
            TradeMode = (int)room.TradeType,
            Tags = RoomTags.Parse(room.Tags),
            AllowPets = room.AllowPets,
            WhoCanMute = (int)room.MuteType,
            WhoCanKick = (int)room.KickType,
            WhoCanBan = (int)room.BanType,
            ChatFlood = (int)room.ChatFloodType,
            Settings = new()
            {
                AllowPetsEat = room.AllowPetsEat,
                AllowWalkThrough = room.AllowBlocking,
                LeaveOnDoorTile = room.LeaveOnDoorTile,
                IdleSleep = room.IdleSleepEnabled,
                IdleSleepSeconds = room.IdleSleepTimeoutSeconds,
                IdleKick = room.IdleAutokickEnabled,
                IdleKickSeconds = room.IdleAutokickTimeoutSeconds,
                MuteAllPets = room.MuteAllPets,
            },
            Wired = new()
            {
                ModifyMask = (int)room.WiredModifyPermissionMask,
                ReadMask = (int)room.WiredReadPermissionMask,
                Timezone = room.WiredTimezone,
            },
        };

    /// <summary>The floor plan and walls of a room of this hotel. Only a model of the hotel's is named: a room's own means nothing elsewhere.</summary>
    public static RoomCopyModel DescribeModel(RoomEntity room) =>
        new()
        {
            Name = room.RoomModelEntity.Custom ? null : room.RoomModelEntity.Name,
            Map = RoomModelProvider.CleanModelString(room.RoomModelEntity.Model).Split('\r'),
            DoorX = room.RoomModelEntity.DoorX,
            DoorY = room.RoomModelEntity.DoorY,
            DoorDirection = (int)room.RoomModelEntity.DoorRotation,
            WallHeight = room.WallHeight,
            HideWalls = room.HideWalls,
            WallThickness = (int)room.ThicknessWall,
            FloorThickness = (int)room.ThicknessFloor,
        };

    private static string? Painted(string? paint, string? standard) =>
        string.IsNullOrWhiteSpace(paint) ? standard : paint;

    /// <summary>
    /// How one gets in. A password is not told, so the room rings instead; a new user lobby is
    /// the other hotel's and opens.
    /// </summary>
    private static RoomDoorModeType DoorMode(int doorMode) =>
        (RoomDoorModeType)doorMode switch
        {
            RoomDoorModeType.Password => RoomDoorModeType.Locked,
            RoomDoorModeType.NoobLobby => RoomDoorModeType.Open,
            var known when Enum.IsDefined(known) => known,
            _ => RoomDoorModeType.Open,
        };

    private static T Or<T>(int? value, T standard)
        where T : struct, Enum
    {
        if (value is not { } number)
            return standard;

        var known = (T)Enum.ToObject(typeof(T), number);

        return Enum.IsDefined(known) ? known : standard;
    }
}

using System.Collections.Generic;
using System.Linq;
using Turbo.Primitives.Packets;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;

namespace Turbo.Protocol.Serializers.Userdefinedroomevents.Data;

internal class WiredDataSerializer
{
    public static void Serialize(IServerPacket packet, WiredDataSnapshot snapshot)
    {
        packet.WriteInteger(snapshot.FurniLimit).WriteInteger(snapshot.StuffIds.Count);

        foreach (var stuffId in snapshot.StuffIds)
            packet.WriteInteger(stuffId);

        packet.WriteInteger(snapshot.StuffIds2.Count);

        foreach (var stuffId in snapshot.StuffIds2)
            packet.WriteInteger(stuffId);

        packet
            .WriteInteger(snapshot.StuffTypeId)
            .WriteInteger(snapshot.Id)
            .WriteString(snapshot.StringParam)
            .WriteInteger(snapshot.IntParams.Count);

        foreach (var intParam in snapshot.IntParams)
            packet.WriteInteger(intParam);

        packet.WriteInteger(snapshot.VariableIds.Count);

        // Zero is "no variable in this slot", sent as "0" as Habbo sends it (official client
        // capture, WIN63-202610121709: Variable Age ["0","0"], Variable FX ["0","0","0"]).
        foreach (var variableId in snapshot.VariableIds)
            packet.WriteString(variableId.ToString());

        packet.WriteInteger(snapshot.FurniSourceTypes.Count);

        foreach (var furniSourceType in snapshot.FurniSourceTypes)
            packet.WriteInteger(
                (int)WiredFurniSourceTypeExtensions.GetProtocolId(furniSourceType[0])
            );

        packet.WriteInteger(snapshot.PlayerSourceTypes.Count);

        foreach (var userSourceType in snapshot.PlayerSourceTypes)
            packet.WriteInteger(
                (int)WiredPlayerSourceTypeExtensions.GetProtocolId(userSourceType[0])
            );

        packet.WriteInteger(snapshot.Code);

        SerializeSpecifics(packet, snapshot.DefinitionSpecifics);

        packet.WriteBoolean(snapshot.AdvancedMode);

        SerializeInputSources(packet, snapshot);

        packet.WriteBoolean(snapshot.AllowWallFurni);

        SerializeSpecifics(packet, snapshot.TypeSpecifics);

        packet.WriteInteger(snapshot.ContextSnapshots.Count);

        foreach (var context in snapshot.ContextSnapshots)
            SerializeWiredContext(packet, context);

        packet.WriteInteger(snapshot.DefaultIntParams.Count);

        foreach (var intParam in snapshot.DefaultIntParams)
            packet.WriteInteger(intParam);
    }

    private static void SerializeSpecifics(IServerPacket packet, List<object> specifics)
    {
        foreach (var specific in specifics)
        {
            if (specific is null)
                continue;

            switch (specific)
            {
                case int intValue:
                    packet.WriteInteger(intValue);
                    break;
                case string stringValue:
                    packet.WriteString(stringValue);
                    break;
                case bool boolValue:
                    packet.WriteBoolean(boolValue);
                    break;
                case byte byteValue:
                    packet.WriteByte(byteValue);
                    break;
                default:
                    break;
            }
        }
    }

    /// <summary>
    /// Each slot's allowed sources go out in ascending id order, as Habbo sends them whatever the
    /// default (every official editor-open capture, e.g. [[0,100,201]] with default 100); the
    /// editor's "next" arrow and a merged section's type switch step through them in that order.
    /// The defaults follow on their own.
    /// </summary>
    private static void SerializeInputSources(IServerPacket packet, WiredDataSnapshot snapshot)
    {
        packet.WriteInteger(snapshot.AllowedFurniSources.Count);

        foreach (var furniSourceList in snapshot.AllowedFurniSources)
        {
            packet.WriteInteger(furniSourceList.Length);

            foreach (
                var id in furniSourceList
                    .Select(x => (int)WiredFurniSourceTypeExtensions.GetProtocolId(x))
                    .Order()
            )
                packet.WriteInteger(id);
        }

        packet.WriteInteger(snapshot.AllowedPlayerSources.Count);

        foreach (var userSourceList in snapshot.AllowedPlayerSources)
        {
            packet.WriteInteger(userSourceList.Length);

            foreach (
                var id in userSourceList
                    .Select(x => (int)WiredPlayerSourceTypeExtensions.GetProtocolId(x))
                    .Order()
            )
                packet.WriteInteger(id);
        }

        packet.WriteInteger(snapshot.DefaultFurniSources.Count);

        foreach (var type in snapshot.DefaultFurniSources)
            packet.WriteInteger((int)WiredFurniSourceTypeExtensions.GetProtocolId(type[0]));

        packet.WriteInteger(snapshot.DefaultPlayerSources.Count);

        foreach (var type in snapshot.DefaultPlayerSources)
            packet.WriteInteger((int)WiredPlayerSourceTypeExtensions.GetProtocolId(type[0]));
    }

    private static void SerializeWiredContext(
        IServerPacket packet,
        WiredVariableContextSnapshot context
    )
    {
        packet.WriteInteger((int)context.ContextType);

        switch (context)
        {
            case WiredVariableAllInRoomSnapshot allInRoom:
                packet.WriteInteger(allInRoom.AllVariablesHash.Value);
                break;
            case WiredVariableInfoAndHoldersSnapshot infoAndHolders:
                WiredVariableSerializer.Serialize(packet, infoAndHolders.Variable);
                packet.WriteInteger(infoAndHolders.Holders.Count);

                foreach (var (objectId, value) in infoAndHolders.Holders)
                    packet.WriteInteger(objectId).WriteInteger(value);
                break;
            case WiredVariableInfoAndValueSnapshot infoAndValue:
                WiredVariableSerializer.Serialize(packet, infoAndValue.Variable);
                packet.WriteInteger(infoAndValue.Value.ToClient());
                break;
            // SharedVariableList: per variable its room id and name, then the variable.
            case WiredVariableSharedListSnapshot sharedList:
                packet.WriteInteger(sharedList.Variables.Length);

                foreach (var shared in sharedList.Variables)
                {
                    packet.WriteInteger(shared.RoomId).WriteString(shared.RoomName);
                    WiredVariableSerializer.Serialize(packet, shared.Variable);
                }
                break;
            // TextPlaceholders: the placeholder names, then the capturer names.
            case WiredTextPlaceholdersSnapshot textPlaceholders:
                packet.WriteInteger(textPlaceholders.PlaceholderNames.Length);

                foreach (var name in textPlaceholders.PlaceholderNames)
                    packet.WriteString(name);

                packet.WriteInteger(textPlaceholders.CapturerNames.Length);

                foreach (var name in textPlaceholders.CapturerNames)
                    packet.WriteString(name);
                break;
            // VariableLeaderboardContext: overlay, tile, candidate count, then per choice its id,
            // technical name, persisted, has value and applicable Level Up count.
            case WiredVariableLeaderboardContextSnapshot leaderboard:
                packet
                    .WriteInteger(leaderboard.OverlayInstanceId)
                    .WriteInteger(leaderboard.TileX)
                    .WriteInteger(leaderboard.TileY)
                    .WriteInteger(leaderboard.TotalCandidateCount)
                    .WriteInteger(leaderboard.Choices.Length);

                foreach (var choice in leaderboard.Choices)
                    packet
                        .WriteString(choice.VariableId)
                        .WriteString(choice.TechnicalName)
                        .WriteBoolean(choice.Persistent)
                        .WriteBoolean(choice.HasValue)
                        .WriteInteger(choice.ApplicableLevelUpCount);
                break;
            case WiredGroupsContextSnapshot groups:
                packet.WriteInteger(groups.Groups.Length);

                foreach (var (groupId, name) in groups.Groups)
                    packet.WriteInteger(groupId).WriteString(name);
                break;
            case WiredUiInputsContextSnapshot uiInputs:
                packet.WriteInteger(uiInputs.InputPaths.Length);

                foreach (var path in uiInputs.InputPaths)
                    packet.WriteString(path);
                break;
            case WiredContextMenuItemsContextSnapshot menuItems:
                packet.WriteInteger(menuItems.Items.Length);

                foreach (var (furniId, name, forUsers) in menuItems.Items)
                    packet.WriteInteger(furniId).WriteString(name).WriteBoolean(forUsers);
                break;
            case WiredSpeechVisibilityContextSnapshot speechVisibility:
                packet.WriteBoolean(speechVisibility.IsInForce);
                break;
            case WiredEffectsContextSnapshot effects:
                packet.WriteInteger(effects.EffectIds.Length);

                foreach (var effectId in effects.EffectIds)
                    packet.WriteInteger(effectId);
                break;
            default:
                break;
        }
    }
}

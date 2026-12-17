using Turbo.Primitives.Packets;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Snapshots.Wired;

namespace Turbo.Protocol.Serializers.Userdefinedroomevents.Data;

/// <summary>
/// A wired window, as habbo-js 140 <c>UnknownClass_ece851.readFrom</c> reads it: int furni, short
/// type, string window group, string title, then what its type holds.
/// </summary>
internal static class WiredUiSerializer
{
    public static void Serialize(IServerPacket packet, WiredUiSnapshot ui)
    {
        packet
            .WriteInteger(ui.FurniId)
            .WriteShort((short)ui.Type)
            .WriteString(ui.WindowGroup)
            .WriteString(ui.Title);

        switch (ui.Type)
        {
            case WiredUiType.Notification:
                packet.WriteString(ui.Body).WriteString(ui.PrimaryLabel);
                break;
            case WiredUiType.Warning:
                packet
                    .WriteString(ui.Body)
                    .WriteString(ui.PrimaryLabel)
                    .WriteBoolean(ui.SecondaryLabel is not null);

                if (ui.SecondaryLabel is not null)
                    packet.WriteString(ui.SecondaryLabel);
                break;
            case WiredUiType.Confirmation:
                packet
                    .WriteString(ui.Body)
                    .WriteString(ui.PrimaryLabel)
                    .WriteString(ui.SecondaryLabel ?? string.Empty);
                break;
            case WiredUiType.Keyboard:
                packet.WriteInteger(ui.KeyCodes.Length);

                foreach (var keyCode in ui.KeyCodes)
                    packet.WriteInteger(keyCode);

                packet.WriteBoolean(ui.BindWasdToArrows).WriteBoolean(ui.RepeatWhenPressed);
                break;
            case WiredUiType.Cutscene:
                packet.WriteString(ui.WindowId).WriteInteger(ui.Options.Length);

                foreach (var option in ui.Options)
                    packet.WriteString(option.OptionId).WriteString(option.Text);
                break;
        }
    }
}

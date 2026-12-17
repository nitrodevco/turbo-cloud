using Turbo.Primitives.Packets;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Snapshots.Wired;

namespace Turbo.Protocol.Parsers.Userdefinedroomevents.Data;

/// <summary>
/// A wired window as its editor writes it (habbo-js 140
/// <c>UnknownClass_ece851.getMessageArray</c>). A type that is none of the known ones is kept as
/// it came, with nothing more read: the room refuses it as another furni's.
/// </summary>
internal static class WiredUiParser
{
    // An option is two strings, each two bytes long at the least.
    private const int OPTION_BYTES = 4;

    public static WiredUiSnapshot Parse(IClientPacket packet)
    {
        var ui = new WiredUiSnapshot
        {
            FurniId = packet.PopInt(),
            Type = (WiredUiType)packet.PopShort(),
            WindowGroup = packet.PopString(),
            Title = packet.PopString(),
        };

        switch (ui.Type)
        {
            case WiredUiType.Notification:
                return ui with { Body = packet.PopString(), PrimaryLabel = packet.PopString() };
            case WiredUiType.Warning:
                return ui with
                {
                    Body = packet.PopString(),
                    PrimaryLabel = packet.PopString(),
                    SecondaryLabel = packet.PopBoolean() ? packet.PopString() : null,
                };
            case WiredUiType.Confirmation:
                return ui with
                {
                    Body = packet.PopString(),
                    PrimaryLabel = packet.PopString(),
                    SecondaryLabel = packet.PopString(),
                };
            case WiredUiType.Keyboard:
                return ui with
                {
                    KeyCodes = [.. packet.PopList(bytesPerItem: 4, p => p.PopInt())],
                    BindWasdToArrows = packet.PopBoolean(),
                    RepeatWhenPressed = packet.PopBoolean(),
                };
            case WiredUiType.Cutscene:
                return ui with
                {
                    WindowId = packet.PopString(),
                    Options =
                    [
                        .. packet.PopList(OPTION_BYTES, p => new WiredUiOptionSnapshot
                        {
                            OptionId = p.PopString(),
                            Text = p.PopString(),
                        }),
                    ],
                };
            default:
                return ui;
        }
    }
}

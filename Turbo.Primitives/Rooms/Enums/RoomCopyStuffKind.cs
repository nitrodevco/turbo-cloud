using System.Text.Json.Serialization;

namespace Turbo.Primitives.Rooms.Enums;

/// <summary>The shapes a floor furni's state comes in, as the copy names them.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<RoomCopyStuffKind>))]
public enum RoomCopyStuffKind
{
    Legacy,
    Map,
    Strings,
    Numbers,
    Vote,
    Highscore,
    Crackable,
    Empty,
}

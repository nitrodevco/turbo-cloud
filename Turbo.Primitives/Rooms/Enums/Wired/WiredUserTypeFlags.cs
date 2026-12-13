using System;

namespace Turbo.Primitives.Rooms.Enums.Wired;

/// <summary>
/// The kinds of user a wired editor's "User type" checkboxes pick, as the mask it saves
/// (<c>wiredfurni.params.usertype.1</c> Habbo, <c>.2</c> Pet, <c>.4</c> Bot).
/// </summary>
[Flags]
public enum WiredUserTypeFlags
{
    None = 0,
    Player = 1,
    Pet = 2,
    Bot = 4,
}

namespace Turbo.Primitives.Gamedata.Enums;

/// <summary>What taking a library of Habbo's HTML client in does to the hotel's window templates.</summary>
public enum HabboClientTemplateChange
{
    /// <summary>The hotel has no template bundle of it: it gets one.</summary>
    Add = 0,

    /// <summary>Habbo changed the library since the hotel's bundle was built: it is built again.</summary>
    Update = 1,

    /// <summary>The release no longer has the library: the hotel's bundle goes.</summary>
    Remove = 2,
}

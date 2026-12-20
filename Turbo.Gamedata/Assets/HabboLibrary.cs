using System.Collections.Generic;
using Turbo.Primitives.Gamedata.Enums;

namespace Turbo.Gamedata.Assets;

/// <summary>
/// A library Habbo serves, as a sync lists it: its kind and name, the revision it is at, and -
/// where it is not its name - the name its file is downloaded under. An effect library has the
/// numbers of the effects Habbo's effect map lists it under, and its entries there that are no
/// numbered effect (a dance); a pet library its places in Habbo's list of pet types; a clothing
/// library the parts Habbo's figure map lists under it.
/// </summary>
internal sealed record HabboLibrary(
    AssetBundleKind Kind,
    string Name,
    string Revision,
    string? Download = null,
    IReadOnlyList<int>? Numbers = null,
    string? MapEntries = null,
    IReadOnlyList<(string Type, int Number)>? Parts = null
);

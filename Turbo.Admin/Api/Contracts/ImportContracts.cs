using Turbo.Admin.Assets;
using Turbo.Primitives.Gamedata.Snapshots;

namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// What a file dropped on the Import page is, with nothing kept (<c>ImportReading</c>): a library,
/// a picture or sound, the chat bubbles' library, or a gamedata file. Exactly one is set.
/// </summary>
public sealed record ImportReadResponse(
    ImportBundleResponse? Bundle = null,
    AssetFilePlacing? File = null,
    ChatStyleBundlePreview? ChatStyles = null,
    string? Gamedata = null
);

/// <summary>
/// A library as the bundle it would be kept as: whether the hotel has one of the name and it is this
/// very file, whether the name is Habbo's, and for furniture and clothing what would be made of it (<c>ImportBundle</c>).
/// </summary>
/// <param name="Problem">Why nothing can be made of it, though it can be kept.</param>
public sealed record ImportBundleResponse(
    string Kind,
    string Name,
    bool InHotel,
    bool IsUnchanged,
    bool IsHabbo,
    FurnitureDraftResponse? Furniture,
    ClothingBundleSnapshot? Clothing,
    string? Problem
);

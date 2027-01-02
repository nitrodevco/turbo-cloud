namespace Turbo.Admin.Assets;

/// <summary>Where a picture or a sound would be kept in the asset folder, and what is there.</summary>
/// <param name="Path">Its path, <c>c_images/album1584/ABC.gif</c>; null when staff have to say.</param>
/// <param name="IsPicture">A picture; else a sound.</param>
/// <param name="InHotel">The hotel has a file there, which keeping this one replaces.</param>
/// <param name="IsUnchanged">That file is this very one.</param>
/// <param name="IsHabbo">That file is Habbo's.</param>
/// <param name="Problem">Why it can't be kept there; null when it can, or when it has no path yet.</param>
public sealed record AssetFilePlacing(
    string? Path,
    bool IsPicture,
    int? Width,
    int? Height,
    bool InHotel,
    bool IsUnchanged,
    bool IsHabbo,
    string? Problem
);

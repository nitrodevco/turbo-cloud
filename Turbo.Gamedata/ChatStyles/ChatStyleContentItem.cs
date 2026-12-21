using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace Turbo.Gamedata.ChatStyles;

/// <summary>
/// One chat style as a pack holds it (<c>content/chat-styles.json</c>): the id the client knows
/// the bubble by, the asset id its bitmaps are named after, who may speak with it, and the
/// client's reg points. Its bitmaps are the PNG files of <c>content/chat-styles/&lt;assetId&gt;/</c>;
/// <see cref="Bitmaps"/> is what the section reads of them, and is never in the file.
/// </summary>
internal sealed record ChatStyleContentItem
{
    public int? ClientStyleId { get; init; }

    public string? AssetId { get; init; }

    public bool? ClubOnly { get; init; }

    public bool? AmbassadorOnly { get; init; }

    public bool? StaffOnly { get; init; }

    public bool? Purchasable { get; init; }

    public bool? System { get; init; }

    public bool? StaffOverrideable { get; init; }

    public bool? AllowHtml { get; init; }

    public bool? Notification { get; init; }

    /// <summary>The client's reg points, its keys in order; none for a style that has no look yet.</summary>
    public JsonObject? RegPoints { get; init; }

    /// <summary>Each bitmap the style has, by its file's name without the type, as what tells its picture from another.</summary>
    public Dictionary<string, string>? Bitmaps { get; init; }
}

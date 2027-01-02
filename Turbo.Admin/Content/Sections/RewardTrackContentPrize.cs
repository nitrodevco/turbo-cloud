using System.Text.Json.Serialization;
using Turbo.Primitives.Quests.Enums;

namespace Turbo.Admin.Content.Sections;

/// <summary>
/// One prize of a track in a pack. <see cref="Reward"/> is what <see cref="Type"/> gives: a
/// furni's classname, a badge's code, the point type of activity points, a Habbicon's or a pet
/// type's id. A furni is named by its classname because the number the client draws it by is
/// the hotel's own, and an effect, a pet or a bot's clothes of the hotel's own in braces
/// (<see cref="Turbo.Primitives.Packs.ContentNumbers"/>); <see cref="Gives"/> names the furni given when it is another than the one
/// drawn. The amount is 1 when left out.
/// </summary>
internal sealed record RewardTrackContentPrize(
    string? Id,
    int? RequiredPoints,
    [property: JsonConverter(typeof(JsonStringEnumConverter<ProductDisplayType>))]
        ProductDisplayType? Type,
    string? Reward,
    string? Gives,
    string? ExtraParams,
    int? Amount,
    bool? Premium,
    string? Name
);

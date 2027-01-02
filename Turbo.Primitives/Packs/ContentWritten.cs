using System.Globalization;

namespace Turbo.Primitives.Packs;

/// <summary>
/// What became of one item of a batch: the row it is now (<see cref="TargetId"/>; on a dry run
/// of an added item, an empty id), or why the hotel's editor refused it.
/// </summary>
public sealed record ContentWritten(string Key, string? TargetId, string? Refusal)
{
    public static ContentWritten Done(string key, string targetId) => new(key, targetId, null);

    public static ContentWritten Done(string key, int id) =>
        Done(key, id.ToString(CultureInfo.InvariantCulture));

    public static ContentWritten Refused(string key, string why) => new(key, null, why);
}

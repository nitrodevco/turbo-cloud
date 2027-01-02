using System;
using System.Linq;

namespace Turbo.Primitives.Furniture;

/// <summary>
/// The clothing furni: used, one gives its owner the clothing sets its custom params list. A
/// definition is one by its furnidata special type (<c>figure_purchasable_set</c>), which hotels
/// set without a logic of their own.
/// </summary>
public static class PurchasableClothing
{
    public const string LOGIC_NAME = "purchasable_clothing";

    private const char SEPARATOR = ',';

    /// <summary>
    /// The custom params with each piece written as <paramref name="write"/> says, which is given
    /// what stands there: its number, or its name in braces. Those given, the same text, when
    /// nothing is written otherwise.
    /// </summary>
    public static string Write(string customParams, Func<string, string> write)
    {
        var pieces = customParams.Split(SEPARATOR);
        var written = pieces
            .Select(x =>
                x.Trim() is { Length: > 0 } piece && write(piece) is { } ours && ours != piece
                    ? ours
                    : x
            )
            .ToArray();

        return written.SequenceEqual(pieces) ? customParams : string.Join(SEPARATOR, written);
    }
}

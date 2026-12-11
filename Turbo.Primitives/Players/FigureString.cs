using System;
using System.Collections.Generic;
using System.Linq;

namespace Turbo.Primitives.Players;

/// <summary>
/// Shape check for an avatar figure string ("hd-180-1.ch-210-66"): dot separated parts, each a
/// two letter set type followed by dash separated numbers. It says nothing about whether the
/// parts exist or may be worn; it only keeps text that is not a figure at all from being stored
/// and broadcast to a room.
/// </summary>
public static class FigureString
{
    public const int MAX_LENGTH = 512;

    private const int SET_TYPE_LENGTH = 2;

    public static bool IsWellFormed(string? figure)
    {
        if (string.IsNullOrEmpty(figure) || figure.Length > MAX_LENGTH)
            return false;

        foreach (var part in figure.Split('.'))
        {
            var fields = part.Split('-');

            if (fields.Length < 2 || fields[0].Length != SET_TYPE_LENGTH)
                return false;

            foreach (var c in fields[0])
            {
                if (c is < 'a' or > 'z')
                    return false;
            }

            for (var i = 1; i < fields.Length; i++)
            {
                if (fields[i].Length == 0)
                    return false;

                foreach (var c in fields[i])
                {
                    if (c is < '0' or > '9')
                        return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// A figure with its parts of the given set types ("ch", "lg") taken off and the other
    /// figure's parts of those types put on: a kit over a look, the head left as it is. A type
    /// the other figure has no part of is left bare.
    /// </summary>
    public static string WithPartsFrom(
        string figure,
        string other,
        IReadOnlyCollection<string> setTypes
    )
    {
        bool IsSwapped(string part) =>
            setTypes.Contains(part.Split('-')[0], StringComparer.Ordinal);

        return string.Join(
            '.',
            Parts(figure).Where(part => !IsSwapped(part)).Concat(Parts(other).Where(IsSwapped))
        );
    }

    private static string[] Parts(string figure) =>
        figure.Split('.', StringSplitOptions.RemoveEmptyEntries);
}

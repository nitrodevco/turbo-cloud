using System;
using System.Collections.Generic;

namespace Turbo.Gamedata;

/// <summary>
/// The numbers one kind of row can still take, where a row's id is a number the client knows it
/// by and so is chosen, never generated: a palette, a colour or a piece of clothing, an avatar
/// effect, a pet type. A number is taken by a row, and by a record of Habbo's that was given it:
/// also after the hotel removed the row, so the number stays that record's. The next free one is
/// the lowest above every row's that nothing has taken, and that is not set aside either: the
/// numbers of the client's own figure data (<see cref="Figures.ClientFigureNumbers"/>), or those
/// Habbo lists and has yet to be given.
/// </summary>
internal sealed class RowNumbers
{
    private static readonly HashSet<int> NONE = [];

    private readonly HashSet<int> _taken;
    private readonly IReadOnlySet<int> _aside;
    private int _highest;

    /// <param name="rows">The numbers the hotel's rows have.</param>
    /// <param name="held">The numbers Habbo's records were given.</param>
    /// <param name="aside">The numbers the next free one passes over.</param>
    /// <param name="first">The lowest number a row can have.</param>
    public RowNumbers(
        IEnumerable<int> rows,
        IEnumerable<int>? held = null,
        IReadOnlySet<int>? aside = null,
        int first = 1
    )
    {
        _taken = [.. rows];
        _aside = aside ?? NONE;
        _highest = first - 1;

        foreach (var number in _taken)
            _highest = Math.Max(_highest, number);

        _taken.UnionWith(held ?? []);
    }

    /// <summary>Whether no row has the number and no record of Habbo's was given it.</summary>
    public bool IsFree(int number) => !_taken.Contains(number);

    /// <summary>The next free number, without taking it.</summary>
    public int Peek()
    {
        var number = _highest + 1;

        while (_taken.Contains(number) || _aside.Contains(number))
            number++;

        return number;
    }

    /// <summary>Takes the number, when it is free, or else the next free one; the number taken.</summary>
    public int Take(int wanted)
    {
        var number = IsFree(wanted) ? wanted : Peek();

        _taken.Add(number);
        _highest = Math.Max(_highest, number);

        return number;
    }
}

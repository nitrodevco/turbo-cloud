using System;
using System.Collections.Generic;
using Turbo.Primitives.Gamedata;

namespace Turbo.Gamedata;

/// <summary>
/// The numbers one kind of row can still take, where a row's id is a number the client knows it
/// by and so is chosen, never generated: a colour, a piece or a part of clothing, an avatar
/// effect, a pet type, a chat bubble. A number is taken by a row, and by a record of Habbo's that
/// was given it: also after the hotel removed the row, so the number stays that record's. What is
/// Habbo's takes Habbo's number; whatever else, and one of Habbo's whose number is taken, gets the
/// next of the hotel's own range. That is the lowest above every row's in the range, so one that
/// was removed is not given again (a saved look may still name it) until nothing is left above.
/// It is never one set aside: the numbers of the client's own figure data
/// (<see cref="Figures.ClientFigureNumbers"/>), or those about to be asked for.
/// </summary>
internal sealed class RowNumbers
{
    private readonly NumberRange _range;
    private readonly HashSet<int> _taken;
    private readonly HashSet<int> _aside;
    private int _highest;

    /// <param name="range">The hotel's own numbers for this kind.</param>
    /// <param name="rows">The numbers the hotel's rows have.</param>
    /// <param name="held">The numbers Habbo's records were given.</param>
    /// <param name="aside">The numbers the next free one passes over.</param>
    public RowNumbers(
        NumberRange range,
        IEnumerable<int> rows,
        IEnumerable<int>? held = null,
        IEnumerable<int>? aside = null
    )
    {
        _range = range;
        _taken = [.. held ?? []];
        _aside = [.. aside ?? []];
        _highest = range.First - 1;

        foreach (var number in rows)
            Occupy(number);
    }

    /// <summary>Whether no row has the number and no record of Habbo's was given it.</summary>
    public bool IsFree(int number) => !_taken.Contains(number);

    /// <summary>A row has the number.</summary>
    public void Occupy(int number)
    {
        _taken.Add(number);

        if (_range.Contains(number))
            _highest = Math.Max(_highest, number);
    }

    /// <summary>The next free number passes over these from here on.</summary>
    public void SetAside(IEnumerable<int> numbers) => _aside.UnionWith(numbers);

    /// <summary>The next free number of the range, without taking it; null when it is full.</summary>
    public int? Peek() => FirstOpen(_highest + 1, _range.Last) ?? FirstOpen(_range.First, _highest);

    /// <summary>Takes the next free number of the range; <see cref="ArgumentException"/> when it is full.</summary>
    public int TakeNext()
    {
        var number = Peek() ?? throw new ArgumentException(_range.Full);

        Occupy(number);

        return number;
    }

    /// <summary>Takes Habbo's number for one of Habbo's, when it is free, or else the next of the range; the number taken.</summary>
    public int Take(int habbo)
    {
        if (!IsFree(habbo))
            return TakeNext();

        Occupy(habbo);

        return habbo;
    }

    /// <summary>
    /// Takes the number something of the hotel's own came with, when that is a free one of the
    /// range, or else the next; the number taken.
    /// </summary>
    public int TakeOwn(int wanted) => _range.Contains(wanted) ? Take(wanted) : TakeNext();

    private int? FirstOpen(int first, int last)
    {
        for (var number = first; number <= last; number++)
            if (!_taken.Contains(number) && !_aside.Contains(number))
                return number;

        return null;
    }
}

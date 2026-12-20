using System;
using System.Collections.Generic;

namespace Turbo.Gamedata.Figures;

/// <summary>
/// The numbers one kind of figure row - a palette, a colour or a piece of clothing - can still
/// take. A number is taken by a row, and by a record of Habbo's that was given it: also after the
/// hotel removed the row, so the number stays that record's. The next free one is the lowest
/// above every row's that nothing has taken, and that the client's own figure data doesn't use
/// either (<see cref="ClientFigureNumbers"/>).
/// </summary>
internal sealed class FigureNumbers
{
    private readonly HashSet<int> _taken;
    private readonly IReadOnlySet<int> _client;
    private int _highest;

    /// <param name="rows">The numbers the hotel's rows have.</param>
    /// <param name="held">The numbers Habbo's records were given.</param>
    /// <param name="client">The numbers of the client's own.</param>
    public FigureNumbers(IEnumerable<int> rows, IEnumerable<int> held, IReadOnlySet<int> client)
    {
        _taken = [.. rows];
        _client = client;

        foreach (var number in _taken)
            _highest = Math.Max(_highest, number);

        _taken.UnionWith(held);
    }

    /// <summary>Whether no row has the number and no record of Habbo's was given it.</summary>
    public bool IsFree(int number) => !_taken.Contains(number);

    /// <summary>The next free number, without taking it.</summary>
    public int Peek()
    {
        var number = _highest + 1;

        while (_taken.Contains(number) || _client.Contains(number))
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

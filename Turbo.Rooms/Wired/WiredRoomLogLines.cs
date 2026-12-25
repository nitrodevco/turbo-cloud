using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Turbo.Primitives.Rooms.Snapshots.Wired;

namespace Turbo.Rooms.Wired;

/// <summary>
/// Lines of a room's wired log, oldest first: the newest so many of each source, so that what the
/// room writes itself never pushes out what its "write to logs" effects wrote ("An overview of the
/// most recent System and Wired logs. Only the most recent 200 logs are stored per type.",
/// <c>wiredmenu.logs_overview.info</c>).
/// </summary>
internal sealed class WiredRoomLogLines : IReadOnlyCollection<WiredRoomLogEntrySnapshot>
{
    private readonly LinkedList<WiredRoomLogEntrySnapshot> _lines = [];
    private readonly Dictionary<int, int> _countBySource = [];

    public int Count => _lines.Count;

    /// <summary>Adds the newest line; the oldest of its source past <paramref name="keep"/> go.</summary>
    public void Add(WiredRoomLogEntrySnapshot line, int keep)
    {
        _lines.AddLast(line);

        var count = _countBySource.GetValueOrDefault(line.Source) + 1;

        for (var node = _lines.First; node is not null && count > keep; )
        {
            var next = node.Next;

            if (node.Value.Source == line.Source)
            {
                _lines.Remove(node);
                count--;
            }

            node = next;
        }

        _countBySource[line.Source] = count;
    }

    public void AddRange(IEnumerable<WiredRoomLogEntrySnapshot> lines, int keep)
    {
        foreach (var line in lines)
            Add(line, keep);
    }

    /// <summary>Every line, oldest first, leaving none.</summary>
    public List<WiredRoomLogEntrySnapshot> TakeAll()
    {
        var taken = _lines.ToList();

        _lines.Clear();
        _countBySource.Clear();

        return taken;
    }

    public IEnumerator<WiredRoomLogEntrySnapshot> GetEnumerator() => _lines.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

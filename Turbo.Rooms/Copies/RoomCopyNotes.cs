using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Turbo.Primitives.Rooms.Copies;

namespace Turbo.Rooms.Copies;

/// <summary>What a copy loses or changes on its way here, said once and counted, in the order it was met.</summary>
internal sealed class RoomCopyNotes
{
    private readonly List<string> _texts = [];
    private readonly Dictionary<string, int> _counts = [];

    public void Add(string text, int count = 1)
    {
        if (count <= 0)
            return;

        if (!_counts.TryGetValue(text, out var before))
            _texts.Add(text);

        _counts[text] = before + count;
    }

    public ImmutableArray<RoomCopyNote> ToImmutable() =>
        [.. _texts.Select(x => new RoomCopyNote(x, _counts[x]))];
}

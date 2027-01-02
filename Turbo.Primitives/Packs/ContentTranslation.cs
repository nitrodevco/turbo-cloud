using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Text;

namespace Turbo.Primitives.Packs;

/// <summary>
/// One way of writing what the hotel numbers (<see cref="ContentNumbers"/>): in the hotel's
/// numbers, or as a pack names it. Whoever knows where in its data a number is (an outfit, a
/// furni's params, a wired box) gives each to it and writes back what it answers, so the two
/// ways read the same places. What the hotel has nothing for is in <see cref="Missing"/>.
/// </summary>
/// <param name="write">What is written for a token of a kind; null when the hotel has nothing for it.</param>
public sealed class ContentTranslation(Func<ContentNumberKind, string, string?> write)
{
    private const char PART_MARK = '.';
    private const char FIELD_MARK = '-';

    private readonly List<string> _missing = [];

    /// <summary>What it was given that the hotel has not, each as <see cref="ContentNames"/> names it.</summary>
    public ImmutableArray<string> Missing => [.. _missing];

    /// <summary>Why what it was given can't be written here; null when the hotel has all of it.</summary>
    public string? Refusal =>
        _missing.Count == 0 ? null : $"The hotel has no {string.Join(", no ", _missing)}.";

    /// <summary>What is written for a number or a name in braces; the token itself when the hotel has nothing for it.</summary>
    public string Token(ContentNumberKind kind, string token) => Written(kind, token) ?? token;

    /// <summary>
    /// An outfit (<c>hd-180-1.cc-{neon-jacket}-92</c>) with each piece and colour written over;
    /// a piece the hotel has not is left out of it. Text that is no outfit is left as it is.
    /// </summary>
    public string Figure(string figure)
    {
        var parts = new List<string>();

        foreach (var part in PartsOf(figure))
            if (PartOf(part) is { } written)
                parts.Add(written);

        return string.Join(PART_MARK, parts);
    }

    /// <summary>A text whose first field is a number, the fields separated by spaces: a pet's figure, what a pet product is for.</summary>
    public string FirstField(ContentNumberKind kind, string text)
    {
        var start = 0;

        while (start < text.Length && text[start] == ' ')
            start++;

        var end = text.IndexOf(' ', start);

        if (end < 0)
            end = text.Length;

        return end == start
            ? text
            : string.Concat(text.AsSpan(0, start), Token(kind, text[start..end]), text.AsSpan(end));
    }

    private string? Written(ContentNumberKind kind, string token)
    {
        if (write(kind, token) is { } written)
            return written;

        var name = ContentNumbers.WaitsFor(kind, token);

        if (!_missing.Contains(name))
            _missing.Add(name);

        return null;
    }

    private string? PartOf(string part)
    {
        var at = part.IndexOf(FIELD_MARK);

        if (at <= 0 || at == part.Length - 1)
            return part;

        // A name may hold the mark between two fields, so it ends at its brace.
        var from = at + 1;
        var end =
            part[from] == '{' && part.IndexOf('}', from) is > 0 and var close
                ? close + 1
                : part.IndexOf(FIELD_MARK, from);

        if (end < 0)
            end = part.Length;

        if (Written(ContentNumberKind.Piece, part[from..end]) is not { } piece)
            return null;

        var written = new StringBuilder(part, 0, from, part.Length + piece.Length);

        written.Append(piece);

        foreach (var color in part[end..].Split(FIELD_MARK)[1..])
            written.Append(FIELD_MARK).Append(Token(ContentNumberKind.Color, color));

        return written.ToString();
    }

    /// <summary>The parts of an outfit: between its dots, but not those in a name.</summary>
    private static IEnumerable<string> PartsOf(string figure)
    {
        var from = 0;
        var named = false;

        for (var at = 0; at < figure.Length; at++)
        {
            named = figure[at] switch
            {
                '{' => true,
                '}' => false,
                _ => named,
            };

            if (figure[at] != PART_MARK || named)
                continue;

            yield return figure[from..at];
            from = at + 1;
        }

        yield return figure[from..];
    }
}

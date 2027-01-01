using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Turbo.Gamedata.Variables;

/// <summary>
/// Addresses that became others, and what a text that names them says instead: each one and all
/// that is under it moves, so <c>https://a.example/c_images/</c> goes with <c>https://a.example</c>
/// while <c>https://a.example.org</c> stays. Where one is under another the longest counts, and all
/// move at once, so two can take each other's place.
/// </summary>
internal sealed class MovedAddresses
{
    /// <summary>What goes on after an address with the same name or folder: it is another one then.</summary>
    private const string GOES_ON = @"(?![\w.:~%-])";

    private readonly Dictionary<string, string> _moved = new(StringComparer.OrdinalIgnoreCase);
    private readonly Regex? _old;

    public MovedAddresses(IReadOnlyDictionary<string, string> moved)
    {
        foreach (var (from, to) in moved)
            if (from.TrimEnd('/') is { Length: > 0 } old && to.TrimEnd('/') is { Length: > 0 } now)
                _moved[old] = now;

        if (_moved.Count > 0)
            _old = new Regex(
                $"(?:{string.Join('|', _moved.Keys.OrderByDescending(x => x.Length).Select(Regex.Escape))}){GOES_ON}",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
            );
    }

    public string In(string text) => _old?.Replace(text, x => _moved[x.Value]) ?? text;
}

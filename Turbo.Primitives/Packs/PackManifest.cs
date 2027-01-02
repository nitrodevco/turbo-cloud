using System;
using System.Text.RegularExpressions;

namespace Turbo.Primitives.Packs;

/// <summary>
/// What a content pack says of itself in its <c>pack.json</c> (<c>docs/packs.md</c>):
/// <see cref="Key"/> is what the hotel knows it by, so a package with the key of one that is
/// installed updates it; <see cref="Version"/> is its author's to number and is only shown.
/// </summary>
public sealed partial record PackManifest(string Key, string Name, string Version, string Author)
{
    /// <summary>The file at a pack's root that makes a zip one.</summary>
    public const string FILE = "pack.json";

    public const int KEY_MAX_LENGTH = 64;
    public const int NAME_MAX_LENGTH = 128;
    public const int VERSION_MAX_LENGTH = 64;
    public const int AUTHOR_MAX_LENGTH = 128;

    /// <summary>
    /// The manifest of these values, trimmed, a missing author left empty. Throws
    /// <see cref="ArgumentException"/>, with what staff can do about it, for a key that can't
    /// name the pack's folder, or a value that is missing or too long.
    /// </summary>
    public static PackManifest Create(string? key, string? name, string? version, string? author)
    {
        var known = (key ?? string.Empty).Trim();

        if (!KeyPattern().IsMatch(known))
            throw new ArgumentException(
                known.Length == 0
                    ? "The pack has no key."
                    : $"The pack's key \"{known}\" can only have lowercase letters, digits, '-' and '_', and up to {KEY_MAX_LENGTH} of them."
            );

        return new PackManifest(
            known,
            Given(name, "name", NAME_MAX_LENGTH),
            Given(version, "version", VERSION_MAX_LENGTH),
            string.IsNullOrWhiteSpace(author)
                ? string.Empty
                : Given(author, "author", AUTHOR_MAX_LENGTH)
        );
    }

    private static string Given(string? value, string what, int longest) =>
        (value ?? string.Empty).Trim() switch
        {
            { Length: 0 } => throw new ArgumentException($"The pack has no {what}."),
            var given when given.Length > longest => throw new ArgumentException(
                $"The pack's {what} is longer than {longest} characters."
            ),
            var given => given,
        };

    [GeneratedRegex("^[a-z0-9][a-z0-9_-]{0,63}$")]
    private static partial Regex KeyPattern();
}

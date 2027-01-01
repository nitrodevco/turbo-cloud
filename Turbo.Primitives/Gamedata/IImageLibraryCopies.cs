using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Players;

namespace Turbo.Primitives.Gamedata;

/// <summary>
/// Takes pictures other hosts have into the hotel's own image library (<c>c_images/</c> of the
/// asset folder), so that what shows them does not need those hosts. They are kept as uploads are:
/// a publish sends them, and players see them once it has.
/// </summary>
public interface IImageLibraryCopies
{
    /// <summary>
    /// The address players load the hotel's own image library from, ending in <c>/</c>:
    /// <c>https://assets.example.com/c_images/</c>. Null when the hotel has none over https, as one
    /// whose client still loads its pictures from Habbo and that publishes nowhere.
    /// </summary>
    Task<string?> GetAddressAsync(CancellationToken ct);

    /// <summary>
    /// Downloads the pictures at <paramref name="addresses"/> into <paramref name="folder"/> of the
    /// library and answers where each is now, as its path under the library, by the address it was
    /// asked for. One that can't be had, or is no PNG, GIF, JPEG or WebP, is left out and logged.
    /// A picture is named by its content, so taking it again changes nothing.
    /// </summary>
    Task<ImmutableDictionary<string, string>> CopyAsync(
        string folder,
        IReadOnlyCollection<string> addresses,
        PlayerId player,
        CancellationToken ct
    );
}

using System.Linq;
using Turbo.Primitives.Gamedata.Snapshots;

namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// Pieces of clothing to make of the hotel's bundles, and the floor furni that gives its owner
/// those only an owner may wear (<c>ClothingMake</c>).
/// </summary>
public sealed record ClothingMakeRequest(ClothingPieceRequest[]? Pieces, int? FurnitureId);

/// <summary>A piece as staff filled it in (<see cref="ClothingPieceDraft"/>).</summary>
public sealed record ClothingPieceRequest(
    string? Bundle,
    ClothingPartDraft[]? Parts,
    int? PieceId,
    string? Kind,
    string? Gender,
    int? Club,
    bool? Owned,
    string[]? Hides
)
{
    public ClothingPieceDraft ToDraft() =>
        new()
        {
            Bundle = Bundle ?? string.Empty,
            Parts = [.. (Parts ?? []).Where(x => x.Type is not null)],
            PieceId = PieceId,
            Kind = Kind ?? string.Empty,
            Gender = Gender ?? string.Empty,
            Club = Club ?? 0,
            Owned = Owned ?? false,
            Hides = [.. Hides ?? []],
        };
}

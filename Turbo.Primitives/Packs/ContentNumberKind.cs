namespace Turbo.Primitives.Packs;

/// <summary>What the hotel numbers and a pack names (<see cref="ContentNumbers"/>).</summary>
public enum ContentNumberKind
{
    /// <summary>A piece of clothing, as an outfit and a clothing furni name it.</summary>
    Piece = 0,

    /// <summary>A colour of clothing. A pack brings none of its own, so only Habbo's are told apart.</summary>
    Color = 1,

    /// <summary>An avatar effect.</summary>
    Effect = 2,

    /// <summary>A pet type.</summary>
    Pet = 3,
}

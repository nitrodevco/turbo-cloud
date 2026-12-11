namespace Turbo.Primitives.Rooms.Enums;

/// <summary>
/// What a broken Freeze ice block (<c>es_box</c>) leaves. The value is the thousands of the
/// block's state, which is how the client draws it: 1000 a broken block with nothing, 2000 to
/// 7000 a power-up lying on it, and ten more thousands once it is taken (12000 to 17000). As in
/// Arcturus Morningstar (<c>FreezeGame.explodeBox</c>, <c>givePowerUp</c>).
/// </summary>
public enum FreezePowerUpType
{
    /// <summary>The block is whole.</summary>
    Whole = 0,

    /// <summary>Broken, and nothing left on it.</summary>
    None = 1,

    /// <summary>One more tile of blast range.</summary>
    Range = 2,

    /// <summary>One more snowball to have lying at once.</summary>
    Snowball = 3,

    /// <summary>The next snowball blasts diagonally too.</summary>
    Diagonal = 4,

    /// <summary>The next snowball blasts every way at full range.</summary>
    Mega = 5,

    /// <summary>One more life.</summary>
    Life = 6,

    /// <summary>A shield.</summary>
    Shield = 7,
}

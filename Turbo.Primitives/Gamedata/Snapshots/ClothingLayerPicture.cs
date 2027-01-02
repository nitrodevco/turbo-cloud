namespace Turbo.Primitives.Gamedata.Snapshots;

/// <summary>One layer of a clothing bundle as its own pictures draw it, as a PNG: the parts of one number.</summary>
public sealed record ClothingLayerPicture(int Number, byte[] Image);

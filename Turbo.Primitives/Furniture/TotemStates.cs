using System;

namespace Turbo.Primitives.Furniture;

/// <summary>
/// The states of a totem's pieces as the client draws them. The legs (<c>totem_leg</c>, twelve
/// states) are one of three animals in one of four colours, the first of them plain: animal times
/// four, plus the colour. The head (<c>totem_head</c>, fifteen) is one of the same animals: 0 to 2
/// by itself, and from 3 on in the colour of the legs under it, numbered as the legs are. The
/// planet (<c>totem_planet</c>, three) is the moon, the sun or the earth. The Jungle Totem's base,
/// body and head (<c>lt_r26_totem1</c> to <c>3</c>) are the same three pieces under other names.
/// </summary>
public static class TotemStates
{
    /// <summary>The animals, in state order: troll, snake and bird.</summary>
    public const int ANIMALS = 3;

    private const int COLOURS = 4;

    /// <summary>The animal a head in this state is, coloured or not.</summary>
    public static int AnimalOfHead(int headState) =>
        Math.Clamp(
            headState < ANIMALS ? headState : (headState - ANIMALS) / COLOURS,
            0,
            ANIMALS - 1
        );

    /// <summary>The state of a head of this animal: in the colour of the legs under it, or its own without any.</summary>
    public static int HeadOf(int animal, int? legsState) =>
        legsState is { } legs
            ? ANIMALS + (animal * COLOURS) + (Math.Max(0, legs) % COLOURS)
            : animal;
}

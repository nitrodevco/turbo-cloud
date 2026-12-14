namespace Turbo.Rooms.Wired;

/// <summary>
/// One input of a box's editor that writes into the box's text: the characters it takes
/// (<c>TextInputParam</c>/<c>TextAreaParam</c> <c>maxCharacters</c> in habbo-js
/// <c>wired_setup</c>) and, for a text area, the lines (<c>maxLines</c>). An editor with
/// several such inputs joins them with <see cref="SEPARATOR"/>, in the order a box lists them.
/// </summary>
/// <param name="MaxLength">The characters the input takes.</param>
/// <param name="MaxLines">The lines the input takes; 0 when it does not limit them.</param>
public readonly record struct WiredTextField(int MaxLength, int MaxLines = 0)
{
    /// <summary>What an editor writes between two of its inputs (a bot's name and its message).</summary>
    public const char SEPARATOR = '\t';
}

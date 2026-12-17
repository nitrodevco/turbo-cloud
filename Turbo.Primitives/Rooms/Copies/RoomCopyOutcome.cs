using System.Diagnostics.CodeAnalysis;

namespace Turbo.Primitives.Rooms.Copies;

/// <summary>What was made of a copy, or why nothing was, in words for staff.</summary>
public sealed record RoomCopyOutcome<T>
    where T : class
{
    private RoomCopyOutcome(T? value, string? problem)
    {
        Value = value;
        Problem = problem;
    }

    public T? Value { get; }

    /// <summary>Null when there is a <see cref="Value"/>.</summary>
    public string? Problem { get; }

    [MemberNotNullWhen(true, nameof(Value))]
    [MemberNotNullWhen(false, nameof(Problem))]
    public bool Succeeded => Value is not null;

    public static RoomCopyOutcome<T> Of(T value) => new(value, null);

    public static RoomCopyOutcome<T> Refused(string problem) => new(null, problem);
}

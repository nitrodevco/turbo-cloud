namespace Turbo.Primitives.Rooms.Enums.Wired;

/// <summary>
/// A wired editor's comparison. The three-way radio of the altitude, clock, score and level
/// boxes offers the first three only (<c>wiredfurni.params.comparison.0</c> to <c>.2</c>,
/// <c>WiredRules.ThreeWayComparison</c>); the variable boxes offer all six.
/// </summary>
public enum WiredComparisonType
{
    LessThan = 0,
    Equals = 1,
    GreaterThan = 2,
    LessThanOrEquals = 3,
    NotEquals = 4,
    GreaterThanOrEquals = 5,
}

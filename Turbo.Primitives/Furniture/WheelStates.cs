namespace Turbo.Primitives.Furniture;

/// <summary>
/// Habbo wheel state values as the client's <c>FurnitureHabboWheelVisualization</c> reads them:
/// -1 plays the spinning animation, 1..10 lands on that segment, and 0, which it draws nothing
/// new for, is a wheel nobody has spun.
/// </summary>
public static class WheelStates
{
    public const int UNSPUN = 0;
    public const int SPINNING = -1;
    public const int MIN_VALUE = 1;
    public const int MAX_VALUE = 10;
}

namespace Turbo.Primitives.Catalog.Enums;

/// <summary>
/// <c>RecyclerStatus</c>'s status, as the client's <c>RecyclerLogic.setSystemStatus</c> reads it:
/// 2 is closed (the widget draws its disabled border), 3 is the cool down, and anything else is a
/// recycler that can be used.
/// </summary>
public enum RecyclerStatusType
{
    Open = 1,
    Closed = 2,
    Timeout = 3,
}

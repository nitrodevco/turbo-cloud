namespace Turbo.Primitives.Catalog.Enums;

/// <summary>
/// <c>RecyclerFinished</c>'s status (<c>RecyclerLogic.setFinished</c>): 1 empties the slots, 2
/// also tells the player the recycler is closed (<c>recycler.info.closed</c>).
/// </summary>
public enum RecyclerFinishedType
{
    Recycled = 1,
    Failed = 2,
}

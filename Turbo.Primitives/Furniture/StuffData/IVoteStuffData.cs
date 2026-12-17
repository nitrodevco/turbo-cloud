namespace Turbo.Primitives.Furniture.StuffData;

/// <summary>
/// A vote's progress (stuff data 3, Flash's <c>VoteResultStuffData</c>): the state the furni draws,
/// which is its legacy string, and the number it shows.
/// </summary>
public interface IVoteStuffData : IStuffData
{
    public int Result { get; }

    public void SetResult(int result);
}

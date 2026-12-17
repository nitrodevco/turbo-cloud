using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Snapshots.Wired;

namespace Turbo.Primitives.Rooms.Grains;

public partial interface IRoomGrain
{
    /// <summary>
    /// What a wired UI furni holds, for its editor; null when it is not one of this room's or the
    /// player may not modify the room's wired.
    /// </summary>
    public Task<WiredUiSnapshot?> GetWiredUiAsync(
        ActionContext ctx,
        RoomObjectId furniId,
        CancellationToken ct
    );

    /// <summary>Saves a wired UI furni from its editor; the answer says why when it is refused.</summary>
    public Task<WiredUiSaveErrorType> SaveWiredUiAsync(
        ActionContext ctx,
        WiredUiSnapshot ui,
        CancellationToken ct
    );

    /// <summary>A press in a wired window; the room answers the player itself.</summary>
    public Task WiredUiInputAsync(
        ActionContext ctx,
        RoomObjectId furniId,
        int requestId,
        string input,
        string value,
        CancellationToken ct
    );

    /// <summary>
    /// A "Context Menu Item" pressed in the menu of a user (<paramref name="objectId"/> is their
    /// room index) or a furni (its id as wired sends it, negative for a wall item).
    /// </summary>
    public Task SelectWiredContextMenuAsync(
        ActionContext ctx,
        bool isUser,
        int objectId,
        RoomObjectId optionId,
        CancellationToken ct
    );

    /// <summary>The player presses "Skip" to take their camera back from wired.</summary>
    public Task SkipWiredCinematicAsync(ActionContext ctx, CancellationToken ct);

    /// <summary>A Cinematic Speech card ended on the player's screen.</summary>
    public Task WiredCinematicSpeechDoneAsync(
        ActionContext ctx,
        int speechId,
        WiredSpeechDoneReasonType reason,
        CancellationToken ct
    );
}

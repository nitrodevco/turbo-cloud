using System;
using System.Collections.Generic;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Primitives.Rooms.Providers;

public interface IRoomObjectLogicProvider
{
    /// <summary>
    /// Registers a logic type until the result is disposed. <paramref name="contextType"/> is the
    /// context the logic is made with, and so the kind of object it is for: floor furni's
    /// (<see cref="IRoomFloorItemContext"/>), wall furni's, a player's. A furni of the other kind
    /// whose definition names the type runs plain furniture's logic instead.
    /// <paramref name="needsCustomParams"/> says a furni of it does nothing without its
    /// definition's custom params (<see cref="RoomObjectLogicAttribute.NeedsCustomParams"/>).
    /// </summary>
    public IDisposable RegisterLogic(
        string logicType,
        IServiceProvider sp,
        Type contextType,
        Func<IServiceProvider, IRoomObjectContext, IRoomObjectLogic> factory,
        bool needsCustomParams = false
    );
    public IRoomObjectLogic CreateLogicInstance(string logicType, IRoomObjectContext ctx);

    /// <summary>Every logic type registered now, plugins' included, by name.</summary>
    public IReadOnlyList<string> LogicTypes { get; }

    /// <summary>
    /// Of <see cref="LogicTypes"/>, those a furni of the kind can run: wall furni cannot run
    /// floor furni's logic, nor the reverse.
    /// </summary>
    public IReadOnlyList<string> LogicTypesFor(ProductType type);

    /// <summary>Whether a furni of this registered logic does nothing without custom params.</summary>
    public bool NeedsCustomParams(string logicType);

    /// <summary>
    /// Moves on whenever a logic type is registered or taken away (a plugin loading, reloading or
    /// unloading): a loaded room then rebinds its furni whose logic is no longer current.
    /// </summary>
    public int Version { get; }

    /// <summary>
    /// Whether <paramref name="logic"/> is still what its type makes: false once the registration
    /// that made it is gone or replaced (a plugin unloaded or reloaded), and for a fallback made
    /// while its type had none, once it has one.
    /// </summary>
    public bool IsCurrent(IRoomObjectLogic logic);
}

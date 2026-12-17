using System;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic;

/// <summary>One registered logic: whose services make it, the context it takes and how it is made.</summary>
internal sealed record RoomObjectLogicReg(
    IServiceProvider ServiceProvider,
    Type ContextType,
    Func<IServiceProvider, IRoomObjectContext, IRoomObjectLogic> Factory
);

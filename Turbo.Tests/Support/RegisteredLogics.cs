using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Rooms.Providers;

namespace Turbo.Tests.Support;

/// <summary>The furni logics a faked <see cref="IRoomObjectLogicProvider"/> says are registered.</summary>
internal static class RegisteredLogics
{
    /// <summary>Logics either kind of furni can run, for a test that is not about the kind.</summary>
    public static void RegisterLogics(this Fakes fakes, IReadOnlyList<string> logics) =>
        fakes.RegisterLogics(logics, logics, []);

    /// <summary>Logics by the kind of object each is for: <paramref name="other"/> is an avatar's.</summary>
    public static void RegisterLogics(
        this Fakes fakes,
        IReadOnlyList<string> floor,
        IReadOnlyList<string> wall,
        IReadOnlyList<string> other
    )
    {
        fakes.Handlers["get_" + nameof(IRoomObjectLogicProvider.LogicTypes)] = _ =>
            (IReadOnlyList<string>)[.. floor.Union(wall).Union(other)];
        fakes.Handlers[nameof(IRoomObjectLogicProvider.LogicTypesFor)] = call =>
            call.Args[0] is ProductType.Wall ? wall : floor;
    }
}

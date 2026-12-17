using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Logging;
using Turbo.Primitives;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Wall;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Providers;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Object.Logic;
using Turbo.Runtime;

namespace Turbo.Rooms.Providers;

public sealed class RoomObjectLogicProvider(
    IServiceProvider host,
    ILogger<IRoomObjectLogicProvider> logger,
    IOptions<RoomConfig> roomConfig
) : IRoomObjectLogicProvider
{
    private readonly IServiceProvider _host = host;
    private readonly IServiceProvider _hostForPlugins = new PluginHostServiceProvider(host);
    private readonly ILogger<IRoomObjectLogicProvider> _logger = logger;
    private readonly ConcurrentDictionary<string, RoomObjectLogicReg> _logics = [];
    private readonly RoomConfig _roomConfig = roomConfig.Value;

    // The type each logic was asked for, and what that type was registered as then.
    private readonly ConditionalWeakTable<IRoomObjectLogic, Made> _made = [];
    private int _version;

    public IReadOnlyList<string> LogicTypes => [.. _logics.Keys.Order(StringComparer.Ordinal)];

    public IReadOnlyList<string> LogicTypesFor(ProductType type) =>
        [
            .. _logics
                .Where(x => RoomObjectLogics.CanRun(type, x.Value.ContextType))
                .Select(x => x.Key)
                .Order(StringComparer.Ordinal),
        ];

    public int Version => Volatile.Read(ref _version);

    public bool IsCurrent(IRoomObjectLogic logic) =>
        !_made.TryGetValue(logic, out var made)
        || ReferenceEquals(_logics.GetValueOrDefault(made.LogicType), made.Named);

    public IDisposable RegisterLogic(
        string logicType,
        IServiceProvider sp,
        Type contextType,
        Func<IServiceProvider, IRoomObjectContext, IRoomObjectLogic> factory
    )
    {
        var reg = new RoomObjectLogicReg(sp, contextType, factory);

        _logics[logicType] = reg;
        Interlocked.Increment(ref _version);

        return new ActionDisposable(() =>
        {
            if (_logics.TryRemove(new KeyValuePair<string, RoomObjectLogicReg>(logicType, reg)))
                Interlocked.Increment(ref _version);
        });
    }

    public IRoomObjectLogic CreateLogicInstance(string logicType, IRoomObjectContext ctx)
    {
        if (ctx.RoomObject is IRoomItem item)
            logicType = RoomObjectLogics.Resolve(
                logicType,
                item.Definition,
                type => RegistrationFor(type, ctx) is not null,
                _roomConfig.WaterAreaLogicByDefinition
            );

        var named = _logics.GetValueOrDefault(logicType);
        var reg = RegistrationFor(logicType, ctx);

        if (reg is null)
        {
            // A logic type that is unknown, or is another kind of object's (a floor logic on a
            // wall furni), still gets a working item; the warning is what tells us a definition
            // asks for behaviour the server has not implemented yet, or cannot give it.
            var fallback = DefaultFurnitureLogic.For(
                ctx is IRoomWallItemContext ? ProductType.Wall : ProductType.Floor
            );

            _logger.LogWarning(
                "Logic type {LogicType} is {Problem}; object {ObjectId} falls back to {Fallback}",
                logicType,
                named is null ? "not registered" : "for another kind of object",
                ctx.ObjectId,
                fallback
            );

            reg = RegistrationFor(fallback, ctx);
        }

        if (reg is null)
            throw new TurboException(TurboErrorCodeEnum.InvalidLogic);

        var sp = reg.ServiceProvider;

        if (sp != _host)
            sp = new CompositeServiceProvider(sp, _hostForPlugins);

        var logic = reg.Factory(sp, ctx);

        _made.AddOrUpdate(logic, new Made(logicType, named));

        return logic;
    }

    /// <summary>The type's registration, when it makes logic for this kind of object.</summary>
    private RoomObjectLogicReg? RegistrationFor(string logicType, IRoomObjectContext ctx) =>
        _logics.TryGetValue(logicType, out var reg) && reg.ContextType.IsInstanceOfType(ctx)
            ? reg
            : null;

    /// <summary>
    /// What a logic was made for: the type it was asked for and that type's registration then,
    /// null when it had none. A fallback keeps them too, the default's being only what made it.
    /// </summary>
    private sealed record Made(string LogicType, RoomObjectLogicReg? Named);
}

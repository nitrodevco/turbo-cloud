using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Rooms.Grains;

namespace Turbo.Rooms.Object;

public abstract class RoomObjectLogic<TContext>(TContext ctx)
    : RoomGrainComponent((RoomGrain)ctx.Room),
        IRoomObjectLogic
    where TContext : IRoomObjectContext
{
    protected readonly TContext _ctx = ctx;

    public TContext Context => _ctx;

    IRoomObjectContext IRoomObjectLogic.Context => Context;

    public abstract Task OnAttachAsync(CancellationToken ct);

    public abstract Task OnDetachAsync(CancellationToken ct);
}

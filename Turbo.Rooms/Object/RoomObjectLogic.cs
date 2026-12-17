using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Rooms.Grains;

namespace Turbo.Rooms.Object;

public abstract class RoomObjectLogic<TObject, TSelf, TContext>(TContext ctx)
    : RoomGrainComponent((RoomGrain)ctx.Room),
        IRoomObjectLogic<TObject, TSelf, TContext>
    where TObject : IRoomObject<TObject, TSelf, TContext>
    where TContext : IRoomObjectContext<TObject, TSelf, TContext>
    where TSelf : IRoomObjectLogic<TObject, TSelf, TContext>
{
    protected readonly TContext _ctx = ctx;

    public TContext Context => _ctx;

    IRoomObjectContext IRoomObjectLogic.Context => Context;

    public abstract Task OnAttachAsync(CancellationToken ct);

    public abstract Task OnDetachAsync(CancellationToken ct);
}

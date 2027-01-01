using System.Collections.Immutable;
using System.Text.Json;
using Turbo.Database.Context;
using Turbo.Database.Entities.Players;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Players.Wallet;

namespace Turbo.Database.Extensions;

public static class OpenChargeEntityExtensions
{
    public static OpenChargeSnapshot ToSnapshot(this OpenChargeEntity entity) =>
        new()
        {
            PlayerId = (PlayerId)entity.PlayerEntityId,
            Cause = new MovementCause(
                entity.OperationId,
                entity.Cause,
                entity.CauseRef,
                entity.Actor
            )
            {
                FirstSeq = entity.FirstSeq,
            },
            Price = JsonSerializer.Deserialize<ImmutableArray<WalletDebit>>(entity.Price),
            Owed = entity.Owed is null
                ? []
                : JsonSerializer.Deserialize<ImmutableArray<OwedPart>>(entity.Owed),
            HandedOver = entity.HandedOver,
        };

    /// <summary>
    /// Adds to the caller's save that what <paramref name="cause"/> was charged for is handed
    /// over: the transaction that makes it and this commit together. Nothing for a cause that
    /// charged nothing. When the price was given back meanwhile the save fails
    /// (<c>DbUpdateConcurrencyException</c>), and what was bought is not made.
    /// </summary>
    public static void HandOverPaid(this TurboDbContext dbCtx, MovementCause cause)
    {
        if (cause.Charge is not { } part)
            return;

        // The row is not read: the key and the count it must stand at are all the write needs.
        var charge = new OpenChargeEntity
        {
            OperationId = cause.OperationId,
            HandedOver = part.Index,
        };

        dbCtx.OpenCharges.Attach(charge);

        if (part.IsLast)
            dbCtx.OpenCharges.Remove(charge);
        else
            charge.HandedOver = part.Index + 1;
    }
}

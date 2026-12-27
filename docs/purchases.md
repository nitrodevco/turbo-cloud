# Purchases

- [Introduction](#introduction)
- [Buying something](#buying-something)
    - [Goods the database holds](#goods-the-database-holds)
    - [Goods it does not hold](#goods-it-does-not-hold)
    - [Several parts](#several-parts)
- [What happens when something fails](#what-happens-when-something-fails)
- [The recovery](#the-recovery)
- [In tests](#in-tests)

## Introduction

A player who pays gets what they paid for or their money back, never neither and never both,
whatever fails and wherever the server stops. The price is the wallet grain's and the goods are
another grain's, so they can never share one transaction. What joins them is a row, the **open
charge** (`open_charges`, `OpenChargeEntity`):

1. The transaction that takes the price adds it.
2. The transaction that makes the goods deletes it. A refund deletes it in the transaction that
   gives the money back.

One row can be deleted once, so exactly one of the two happens, and the database decides which: also
when a grain call timed out and nobody knows how it ended, or when both run at the same moment. The
table holds only purchases that are not finished, so it is normally empty.

## Buying something

`IGrainFactory.BuyAsync` (`PurchaseExtensions`) does all of it: it charges, runs the hand-over,
and gives the price back when that fails.

```csharp
var purchase = await grains.BuyAsync(
    playerId,
    [new() { CurrencyKind = CurrencyKind.Credits, Amount = 25 }],
    MovementCause.New("shop.chair", playerId.Value, order.Id),
    async goodsCause =>
    {
        var made = await grains
            .GetInventoryGrain(playerId)
            .GrantFurnitureAsync(chairDefinitionId, null, goodsCause, ct);

        return made; // null: it could not be handed over, and the price goes back
    },
    logger,
    ct
);

if (!purchase.IsBought)
    return;
```

- The hand-over makes the goods under the cause it is **given**, not the one the purchase started
  with: that one says which charge the goods close.
- `Outcome` is `Bought`, `NotCharged` (`Debit.Failure` says which currency was short) or `Refused`
  (the hand-over answered null). An exception of the hand-over reaches the caller, once the price
  is on its way back.
- `Bought` with `Goods` null means the goods were made and saved, and only the answer was lost: tell
  the player it worked, and do not name the goods.
- A price of nothing opens no charge. The hand-over runs, and there is nothing to refund.

Never write a `TryDebitAsync` followed by a hand-over and a refund of your own. A server that stops
between them keeps the money, and a refund after a lost answer gives it back for goods that exist.

### Goods the database holds

The transaction that makes the goods closes the charge: `dbCtx.HandOverPaid(cause)`
(`OpenChargeEntityExtensions`), anywhere in it before the save. **Whoever owns the transaction
calls it**, once. What the hotel makes does so already: the inventory's grants and presents, the
furniture custody's own transactions, badges (`GivePurchasedBadgeAsync`), effects
(`GivePurchasedEffectAsync`), memberships (`ExtendPurchasedAsync`,
`RaisePurchasedFurniLimitAsync`), room events, groups, a chest's upgrade.

A custody overload that takes a `dbCtx` leaves it to its caller, whose transaction it is.

`HandOverPaid` does nothing for a cause that charged nothing, so a method that is also used to give
things away needs no second version. When the price went back meanwhile, the save fails with a
`DbUpdateException` and the goods are not made. Let it through: `BuyAsync` settles it.

### Goods it does not hold

What no transaction of the hotel's database makes is bought with `BuyUnrecordedAsync`: a plugin's
own goods (`IPurchaseFulfilment`), a published photo, a rented space. The charge is closed right
after the hand-over answers. A server that stops in that moment gives the price back for something
that was handed over, which is the player's gain and never their loss.

### Several parts

A catalogue offer can hold furni, an effect, a badge and a membership, each made by a grain of its
own and so in a transaction of its own. Such a purchase names its parts (`OwedPart`, kept in the
charge's `owed`), and each transaction but the last counts its part on the row (`handed_over`)
instead of deleting it. `OfferDelivery` does this for offers.

- Until the first part is made, a failure refunds everything.
- From then on nothing is refunded. A part that fails is logged and stays owed, the buyer keeps
  what they got, and the recovery hands over the rest.

The parts go in this order: goods, effects, badges, the furni limit, memberships. A new kind of part
is an `OwedPartType` and a case in `OfferDelivery.HandOverPartAsync`.

## What happens when something fails

| What fails | What the player ends with |
| --- | --- |
| The price is not covered | their money; nothing was charged |
| The goods cannot be made | their money, at once |
| The goods are made, their answer is lost | the goods; the refund finds the charge closed |
| The server stops after the charge | their money, a few minutes after it runs again |
| The server stops, or a grain fails, between two parts | the first parts at once, the rest later |
| The refund itself fails | their money, once the recovery gets through |

## The recovery

`OpenChargeRecovery` (`Turbo.Players`) looks for charges nobody finished and settles them: a refund
when nothing was handed over, `ICatalogPurchaseGrain.ResumePurchaseAsync` when something was. One
that cannot be settled is logged with its operation id, stays, and goes to the back of the line, so
it does not keep the others waiting.

| Setting (`Turbo:Players`) | Default | What it is |
| --- | --- | --- |
| `OpenChargeRecoveryIntervalSeconds` | 30 | how often it looks |
| `OpenChargeRecoveryDelaySeconds` | 120 | how long a purchase is left alone first, and the wait between two attempts; keep it above the 30 seconds a grain call may take |
| `OpenChargeRecoveryBatchSize` | 100 | how many it settles at a time |

A row that stays in `open_charges` for long is a purchase that needs a look: `owed` and
`handed_over` say what the player is still to get, and the log says why they did not. A part that
can never be given (the player has as many of an effect as fit) is retried until somebody removes
the row.

## In tests

`TestWallet.CreateAsync(fakes, db, playerId, credits, diamonds, ct)` registers the real wallet grain
over the test's database: assert on `Credits`, `DiamondCount` and `OpenCharges()`.
`FailingCall.Over(grain, method)` makes one method of a real grain fail, or run and lose its answer
(`AfterItRan`). `MySqlOpenChargeTests` runs a refund and the goods against each other on a real
server.

A fake wallet answers `ChargeAsync` with `WalletDebitResult.Success()`, which opens no charge, so
nothing is refunded. For a refund, answer `Success() with { ChargeOpened = true }`.

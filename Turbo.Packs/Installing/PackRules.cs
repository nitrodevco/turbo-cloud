using System;
using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Packs.Enums;

namespace Turbo.Packs.Installing;

/// <summary>
/// The rules every content section is installed by (<c>docs/packs.md</c>, "The rules"): what
/// becomes of one item of a pack, given what the ledger remembers of it and what the hotel has
/// now. Nothing here reads or writes; <see cref="PackInstaller"/> gathers what is asked for and
/// carries out what is decided.
/// </summary>
internal static class PackRules
{
    public const string STAFF_CHANGED = "Staff changed it since the pack gave it.";
    public const string HOTELS_OWN = "The hotel has its own, which differs.";
    public const string STAFF_REMOVED = "Staff removed what the pack gave.";
    public const string GONE = "It was removed while the pack was being installed.";
    public const string DROPPED =
        "Its row stays unless the install is asked to delete what the pack no longer has.";
    public const string DROPPED_CHANGED =
        "The pack no longer has it, and staff changed it since the pack gave it.";
    public const string DROPPED_KEPT = "The pack no longer has it.";

    /// <summary>The hash the ledger keeps of a value: of what its section compares of it.</summary>
    public static string HashOf(IContentSection section, string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(section.Compared(value))));

    /// <summary>
    /// What to do with <paramref name="item"/>. <paramref name="given"/> is the hotel's row the
    /// ledger says the pack gave or adopted, when it is still there; <paramref name="named"/>
    /// the hotel's row under the item's key. With <paramref name="missing"/>, the item names
    /// something the hotel lacks, so it is not written yet.
    /// <para>
    /// Where people made the hotel differ (<see cref="PackConflict"/>),
    /// <paramref name="takePack"/> is what staff chose, and null what goes by itself: the pack
    /// wins over what staff changed of its own row, and leaves what is the hotel's own or was
    /// deleted. A section that never updates (<see cref="IContentSection.Updates"/>) leaves the
    /// row the pack gave as it is, whatever the pack holds now and staff choose; values are
    /// compared as <paramref name="section"/> compares them
    /// (<see cref="IContentSection.Compared"/>).
    /// </para>
    /// </summary>
    public static PackDecision Decide(
        ContentItem item,
        LedgerItem? ledger,
        ContentRow? given,
        ContentRow? named,
        bool missing,
        bool? takePack,
        IContentSection section
    )
    {
        var packs = ledger is { State: PackItemState.Given or PackItemState.Adopted };

        // What is made once is never made again, nor written over.
        if (packs && given is not null && !section.Updates)
            return new(PackOutcome.Unchanged, false, given.TargetId, null);

        var hash = HashOf(section, item.Value);

        // The row the pack gave follows the pack.
        if (packs && given is not null)
        {
            var current = HashOf(section, given.Value);

            if (current == hash)
                return new(PackOutcome.Unchanged, false, given.TargetId, null);

            if (current == ledger!.GivenHash)
                return Write(PackOutcome.Updated, given.TargetId, missing);

            return takePack ?? true
                ? Write(PackOutcome.Updated, given.TargetId, missing, PackConflict.StaffChanged)
                : new(
                    PackOutcome.Kept,
                    false,
                    given.TargetId,
                    STAFF_CHANGED,
                    PackConflict.StaffChanged
                );
        }

        // A row under the item's key that the pack did not give is the hotel's own, unless the
        // server gave it.
        if (named is not null)
        {
            if (HashOf(section, named.Value) == hash)
                return new(PackOutcome.Adopted, false, named.TargetId, null);

            if (section.IsBuiltIn(named))
                return Write(PackOutcome.Given, named.TargetId, missing);

            return takePack ?? false
                ? Write(PackOutcome.Updated, named.TargetId, missing, PackConflict.HotelsOwn)
                : new(PackOutcome.Kept, false, named.TargetId, HOTELS_OWN, PackConflict.HotelsOwn);
        }

        // What the pack gave and staff removed stays removed, unless they ask for it back.
        if (packs || ledger is { State: PackItemState.Removed })
            return takePack ?? false
                ? Write(PackOutcome.Given, null, missing, PackConflict.StaffRemoved)
                : new(PackOutcome.Removed, false, null, STAFF_REMOVED, PackConflict.StaffRemoved);

        return Write(PackOutcome.Given, null, missing);
    }

    /// <summary>
    /// What the install reports of the item and what the ledger keeps of it, once the section
    /// has written what <paramref name="decision"/> asked for (<paramref name="written"/>, null
    /// when nothing was to be written). <paramref name="stored"/> is the written row as the hotel
    /// has it now, null when it was not read back (a dry run): that is what the ledger remembers
    /// as given, so a value the hotel's editor stores in its own way (a name it trims) is not
    /// taken for a change staff made.
    /// </summary>
    public static (PackItemReport Report, LedgerItem Ledger) Settle(
        ContentItem item,
        LedgerItem? ledger,
        PackDecision decision,
        ImmutableArray<string> missing,
        ContentWritten? written,
        string? stored,
        IContentSection section
    )
    {
        var hash = HashOf(section, item.Value);

        // Whether the ledger already ties the item to the row the decision is about: what
        // happens to that row now must not lose the tie.
        var tied =
            ledger is { State: PackItemState.Given or PackItemState.Adopted }
            && decision.TargetId is not null
            && decision.TargetId == ledger.TargetId;

        if (decision.Write)
        {
            if (written is null or { TargetId: null })
            {
                var why = written?.Refusal ?? GONE;

                return (
                    Report(item, PackOutcome.Refused, decision.TargetId, [], why),
                    tied
                        ? ledger! with
                        {
                            Missing = [],
                            Reason = why,
                        }
                        : new LedgerItem(PackItemState.Refused, null, null, [], why)
                );
            }

            // A dry run answers no id for a row it would add.
            var target = written.TargetId.Length > 0 ? written.TargetId : decision.TargetId;

            return (
                Report(item, decision.Outcome, target, [], null),
                new LedgerItem(
                    tied ? ledger!.State
                        : decision.Outcome == PackOutcome.Given ? PackItemState.Given
                        : PackItemState.Adopted,
                    stored is null ? hash : HashOf(section, stored),
                    target,
                    [],
                    null
                )
            );
        }

        return decision.Outcome switch
        {
            PackOutcome.Unchanged => (
                Report(item, decision.Outcome, decision.TargetId, [], null),
                ledger! with
                {
                    GivenHash = hash,
                    Missing = [],
                    Reason = null,
                }
            ),
            PackOutcome.Adopted => (
                Report(item, decision.Outcome, decision.TargetId, [], null),
                new LedgerItem(PackItemState.Adopted, hash, decision.TargetId, [], null)
            ),
            PackOutcome.Kept when tied => (
                Report(item, decision.Outcome, decision.TargetId, [], decision.Reason),
                ledger! with
                {
                    Missing = [],
                    Reason = decision.Reason,
                }
            ),
            PackOutcome.Kept => (
                Report(item, decision.Outcome, decision.TargetId, [], decision.Reason),
                new LedgerItem(PackItemState.Kept, null, decision.TargetId, [], decision.Reason)
            ),
            PackOutcome.Waiting => (
                Report(item, decision.Outcome, decision.TargetId, missing, null),
                tied
                    ? ledger! with
                    {
                        Missing = missing,
                        Reason = null,
                    }
                    : new LedgerItem(PackItemState.Waiting, null, null, missing, null)
            ),
            _ => (
                Report(item, PackOutcome.Removed, null, [], decision.Reason),
                new LedgerItem(PackItemState.Removed, null, null, [], decision.Reason)
            ),
        };
    }

    /// <summary>How the ledger's state of an item reads in a report of what the hotel holds.</summary>
    public static PackOutcome OutcomeOf(PackItemState state) =>
        state switch
        {
            PackItemState.Given => PackOutcome.Given,
            PackItemState.Adopted => PackOutcome.Adopted,
            PackItemState.Kept => PackOutcome.Kept,
            PackItemState.Waiting => PackOutcome.Waiting,
            PackItemState.Refused => PackOutcome.Refused,
            _ => PackOutcome.Removed,
        };

    /// <summary>An item to write, unless what it names is missing: then it waits.</summary>
    private static PackDecision Write(
        PackOutcome outcome,
        string? targetId,
        bool missing,
        PackConflict? conflict = null
    ) =>
        missing
            ? new(PackOutcome.Waiting, false, targetId, null, conflict)
            : new(outcome, true, targetId, null, conflict);

    private static PackItemReport Report(
        ContentItem item,
        PackOutcome outcome,
        string? targetId,
        ImmutableArray<string> missing,
        string? reason
    ) => new(item.Key, outcome, targetId, missing, reason);
}

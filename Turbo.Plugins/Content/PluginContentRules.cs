using System;
using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using Turbo.Primitives.Plugins.Content;
using Turbo.Primitives.Plugins.Enums;

namespace Turbo.Plugins.Content;

/// <summary>
/// The rules every content section is installed by (<c>docs/packs.md</c>, "The rules"): what
/// becomes of one item of a pack, given what the ledger remembers of it and what the hotel has
/// now. Nothing here reads or writes; <see cref="PluginContent"/> gathers what is asked for and
/// carries out what is decided.
/// </summary>
internal static class PluginContentRules
{
    public const string STAFF_CHANGED = "Staff changed it since the plugin gave it.";
    public const string HOTELS_OWN = "The hotel has its own, which differs.";
    public const string STAFF_REMOVED = "Staff removed what the plugin gave.";
    public const string GONE = "It was removed while the plugin was being installed.";
    public const string DROPPED =
        "Its row stays unless the install is asked to delete what the pack no longer has.";
    public const string DROPPED_CHANGED =
        "The pack no longer has it, and staff changed it since the plugin gave it.";
    public const string DROPPED_KEPT = "The pack no longer has it.";

    /// <summary>The hash the ledger keeps of a value: of what its section compares of it.</summary>
    public static string HashOf(IContentSection section, string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(section.Compared(value))));

    /// <summary>
    /// What to do with <paramref name="item"/>. <paramref name="given"/> is the hotel's row the
    /// ledger says the plugin gave or adopted, when it is still there; <paramref name="named"/>
    /// the hotel's row under the item's key. With <paramref name="missing"/>, the item names
    /// something the hotel lacks, so it is not written yet. For a section that never updates
    /// (<see cref="IContentSection.Updates"/>), the row the plugin gave is left as it is,
    /// whatever the pack holds now; values are compared as <paramref name="section"/> compares
    /// them (<see cref="IContentSection.Compared"/>).
    /// </summary>
    public static ContentDecision Decide(
        ContentItem item,
        LedgerItem? ledger,
        ContentRow? given,
        ContentRow? named,
        bool missing,
        bool overwrite,
        IContentSection section
    )
    {
        var plugins = ledger is { State: PluginContentState.Given or PluginContentState.Adopted };

        // What is made once is never made again, nor written over.
        if (plugins && given is not null && !section.Updates)
            return new(PluginContentOutcome.Unchanged, false, given.TargetId, null);

        var hash = HashOf(section, item.Value);

        // The row the plugin gave: it follows the plugin while staff leave it as it was given.
        if (plugins && given is not null)
        {
            var current = HashOf(section, given.Value);

            if (current == hash)
                return new(PluginContentOutcome.Unchanged, false, given.TargetId, null);

            return current == ledger!.GivenHash || overwrite
                ? Write(PluginContentOutcome.Updated, given.TargetId, missing)
                : new(PluginContentOutcome.Kept, false, given.TargetId, STAFF_CHANGED);
        }

        // A row under the item's key that the plugin did not give is the hotel's own, unless the
        // server gave it.
        if (named is not null)
        {
            if (HashOf(section, named.Value) == hash)
                return new(PluginContentOutcome.Adopted, false, named.TargetId, null);

            // Given, not adopted, so that it goes with the plugin and the server's comes back.
            if (section.IsBuiltIn(named))
                return Write(PluginContentOutcome.Given, named.TargetId, missing);

            return overwrite
                ? Write(PluginContentOutcome.Updated, named.TargetId, missing)
                : new(PluginContentOutcome.Kept, false, named.TargetId, HOTELS_OWN);
        }

        // What the plugin gave and staff removed stays removed.
        if (plugins || ledger is { State: PluginContentState.Removed })
            return new(PluginContentOutcome.Removed, false, null, STAFF_REMOVED);

        return Write(PluginContentOutcome.Given, null, missing);
    }

    /// <summary>
    /// What the install reports of the item and what the ledger keeps of it, once the section
    /// has written what <paramref name="decision"/> asked for (<paramref name="written"/>, null
    /// when nothing was to be written). <paramref name="stored"/> is the written row as the hotel
    /// has it now, null when it was not read back (a dry run): that is what the ledger remembers
    /// as given, so a value the hotel's editor stores in its own way (a name it trims) is not
    /// taken for a change staff made.
    /// </summary>
    public static (PluginContentItemReport Report, LedgerItem Ledger) Settle(
        ContentItem item,
        LedgerItem? ledger,
        ContentDecision decision,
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
            ledger is { State: PluginContentState.Given or PluginContentState.Adopted }
            && decision.TargetId is not null
            && decision.TargetId == ledger.TargetId;

        if (decision.Write)
        {
            if (written is null or { TargetId: null })
            {
                var why = written?.Refusal ?? GONE;

                return (
                    Report(item, PluginContentOutcome.Refused, decision.TargetId, [], why),
                    tied
                        ? ledger! with
                        {
                            Missing = [],
                            Reason = why,
                        }
                        : new LedgerItem(PluginContentState.Refused, null, null, [], why)
                );
            }

            // A dry run answers no id for a row it would add.
            var target = written.TargetId.Length > 0 ? written.TargetId : decision.TargetId;

            return (
                Report(item, decision.Outcome, target, [], null),
                new LedgerItem(
                    tied ? ledger!.State
                        : decision.Outcome == PluginContentOutcome.Given ? PluginContentState.Given
                        : PluginContentState.Adopted,
                    stored is null ? hash : HashOf(section, stored),
                    target,
                    [],
                    null
                )
            );
        }

        return decision.Outcome switch
        {
            PluginContentOutcome.Unchanged => (
                Report(item, decision.Outcome, decision.TargetId, [], null),
                ledger! with
                {
                    GivenHash = hash,
                    Missing = [],
                    Reason = null,
                }
            ),
            PluginContentOutcome.Adopted => (
                Report(item, decision.Outcome, decision.TargetId, [], null),
                new LedgerItem(PluginContentState.Adopted, hash, decision.TargetId, [], null)
            ),
            PluginContentOutcome.Kept when tied => (
                Report(item, decision.Outcome, decision.TargetId, [], decision.Reason),
                ledger! with
                {
                    Missing = [],
                    Reason = decision.Reason,
                }
            ),
            PluginContentOutcome.Kept => (
                Report(item, decision.Outcome, decision.TargetId, [], decision.Reason),
                new LedgerItem(
                    PluginContentState.Kept,
                    null,
                    decision.TargetId,
                    [],
                    decision.Reason
                )
            ),
            PluginContentOutcome.Waiting => (
                Report(item, decision.Outcome, decision.TargetId, missing, null),
                tied
                    ? ledger! with
                    {
                        Missing = missing,
                        Reason = null,
                    }
                    : new LedgerItem(PluginContentState.Waiting, null, null, missing, null)
            ),
            _ => (
                Report(item, PluginContentOutcome.Removed, null, [], decision.Reason),
                new LedgerItem(PluginContentState.Removed, null, null, [], decision.Reason)
            ),
        };
    }

    /// <summary>How the ledger's state of an item reads in a report of what the hotel holds.</summary>
    public static PluginContentOutcome OutcomeOf(PluginContentState state) =>
        state switch
        {
            PluginContentState.Given => PluginContentOutcome.Given,
            PluginContentState.Adopted => PluginContentOutcome.Adopted,
            PluginContentState.Kept => PluginContentOutcome.Kept,
            PluginContentState.Waiting => PluginContentOutcome.Waiting,
            PluginContentState.Refused => PluginContentOutcome.Refused,
            _ => PluginContentOutcome.Removed,
        };

    /// <summary>An item to write, unless what it names is missing: then it waits.</summary>
    private static ContentDecision Write(
        PluginContentOutcome outcome,
        string? targetId,
        bool missing
    ) =>
        missing
            ? new(PluginContentOutcome.Waiting, false, targetId, null)
            : new(outcome, true, targetId, null);

    private static PluginContentItemReport Report(
        ContentItem item,
        PluginContentOutcome outcome,
        string? targetId,
        ImmutableArray<string> missing,
        string? reason
    ) => new(item.Key, outcome, targetId, missing, reason);
}

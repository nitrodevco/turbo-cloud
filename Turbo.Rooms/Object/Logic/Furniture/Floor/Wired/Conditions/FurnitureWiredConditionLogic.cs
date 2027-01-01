using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;

public abstract class FurnitureWiredConditionLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredLogic(stuffDataFactory, ctx), IWiredCondition
{
    public override WiredType WiredType => WiredType.Condition;

    private int _quantifierCode = 0;

    /// <summary>
    /// What this box's shared quantifier radio counts. The server declares it and the client
    /// only draws it; <see cref="WiredQuantifierType.None"/> hides the radio, which is why the
    /// quantifier of most boxes stays zero.
    /// </summary>
    protected virtual WiredQuantifierType QuantifierType => WiredQuantifierType.None;

    public override List<Type> GetDefinitionSpecificTypes() =>
        [.. base.GetDefinitionSpecificTypes(), typeof(int)];

    // Nothing is stored: the client sends the quantifier code back and nothing else.
    public override List<object> GetTypeSpecifics() =>
        [.. base.GetTypeSpecifics(), (byte)QuantifierType, SendsInvert];

    /// <summary>
    /// The invert flag the editor is sent, which only words the quantifier radio
    /// (<c>wiredfurni.params.quantifier.*.neg.</c>, AS3 UserDefinedRoomEventsCtrl.as:509-515):
    /// a "not" box's, unless Habbo files the box as one of its own.
    /// </summary>
    protected virtual bool SendsInvert => IsNegative();

    public int GetQuantifierCode() => _quantifierCode;

    public bool GetIsInvert() => IsNegative();

    public byte GetQuantifierType() => (byte)QuantifierType;

    /// <summary>The "not" boxes derive from their positive twin and flip this.</summary>
    public virtual bool IsNegative() => false;

    /// <summary>
    /// Evaluates the box. A negative box flips the outcome of <see cref="EvaluateCore"/>, so a
    /// concrete condition only states the positive rule.
    /// </summary>
    public bool Evaluate(IWiredProcessingContext ctx)
    {
        bool result;

        try
        {
            result = EvaluateCore(ctx);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(
                ex,
                "Wired condition {WiredCode} failed in room {RoomId}",
                WiredCode,
                _roomGrain.RoomId
            );

            result = false;
        }

        return IsNegative() ? !result : result;
    }

    protected virtual bool EvaluateCore(IWiredProcessingContext ctx) => false;

    /// <summary>
    /// A condition keeps no text unless its editor has an input for one: the editor of a box
    /// without one writes an empty text (habbo-js
    /// <c>wired_setup/DefaultElement.readStringParamFromForm</c>), so whatever came in its place
    /// did not come from the editor. The conditions with an input override this with its limit.
    /// </summary>
    protected override int GetStringParamMaxLength() => 0;

    /// <summary>
    /// The longest name the time and date editors' timezone dropdown can write: the dropdown
    /// lists the hotel's <c>wired.timezones</c>, and no zone of the tz database has a longer
    /// name than <c>America/Argentina/ComodRivadavia</c> (habbo-js
    /// <c>conditions/ObfDefaultConditionType_02a.js</c>).
    /// </summary>
    protected const int TIMEZONE_MAX_LENGTH = 32;

    /// <summary>Whether the box's text is a timezone (Time Matches, Date Matches).</summary>
    protected virtual bool TextIsATimezone => false;

    /// <summary>
    /// A timezone the server does not know is stored as none, the room's own: Habbo opened Time
    /// Matches and Date Matches saved with "Mars/Olympus" with no timezone, and kept
    /// "Europe/Helsinki", which its list does not offer (official client capture 2026-12-21,
    /// qlab-ctx29 c10 to c12).
    /// </summary>
    public override Task<bool> ApplyWiredUpdateAsync(
        ActionContext ctx,
        UpdateWiredMessage update,
        CancellationToken ct
    ) =>
        base.ApplyWiredUpdateAsync(
            ctx,
            TextIsATimezone && !WiredTimeZones.IsKnown(update.StringParam)
                ? update with
                {
                    StringParam = string.Empty,
                }
                : update,
            ct
        );

    /// <summary>
    /// Folds per-target outcomes with the box quantifier: zero requires every target to
    /// match, anything else is satisfied by one. Over an empty set "all of them match" holds and
    /// "any of them matches" does not (official client capture, Has Variable and Variable Value).
    /// The outcomes are read lazily and only until they decide: the first miss settles "all", the
    /// first match settles "any" (which used to ask every remaining target, each a tile walk or a
    /// variable read), so a caller passes them as a lazy <c>Select</c> that reads nothing else.
    /// </summary>
    protected bool Quantify(IEnumerable<bool> results, bool requireAll)
    {
        foreach (var result in results)
        {
            if (result != requireAll)
                return result;
        }

        return requireAll;
    }

    /// <summary>The client "require all" radio, stored as int param 0 on most conditions.</summary>
    protected bool RequiresAll(int paramIndex = 0) => GetIntParamOrDefault(paramIndex, false);

    /// <summary>
    /// What the shared quantifier radio asks for: "all match" (code 0) or "any matches" (1). A box
    /// that shows no radio (<see cref="WiredQuantifierType.None"/>) requires all. Read from the
    /// saved box, so a save counts from the next evaluation on.
    /// </summary>
    protected bool QuantifierRequiresAll =>
        QuantifierType == WiredQuantifierType.None || GetSavedQuantifierCode() == 0;

    private int GetSavedQuantifierCode() =>
        _wiredData?.DefinitionSpecifics is [int code, ..] ? code : _quantifierCode;

    protected override async Task FillInternalDataAsync(CancellationToken ct)
    {
        await base.FillInternalDataAsync(ct);

        _quantifierCode = _wiredData.GetDefinitionParam<int>(0);
    }
}

using System.Collections.Generic;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Variables;

/// <summary>
/// Mirrors another variable under a new name: reads and writes go to the source. The source
/// is the single picked variable id; the box takes its target type.
/// </summary>
[RoomObjectLogic("wf_var_echo")]
public class WiredVariableEcho(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureWiredVariableLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredVariableBoxType.Echo;

    public override int GetMaxVariableIds() => 1;

    protected override WiredVariableTargetType TargetType =>
        GetSource()?.GetVarSnapshot().TargetType ?? WiredVariableTargetType.None;

    protected override WiredAvailabilityType AvailabilityType =>
        GetSource()?.GetVarSnapshot().AvailabilityType ?? WiredAvailabilityType.Unknown;

    protected override WiredVariableFlags Flags =>
        GetSource()?.GetVarSnapshot().Flags ?? WiredVariableFlags.None;

    public override List<WiredVariableContextSnapshot> GetWiredContextSnapshots() =>
        AllVariablesContext();

    /// <summary>
    /// A pointer cannot be echoed: Habbo refused an Echo of one and kept what the box held
    /// (official client capture 2026-12-21, qlab-ctx29 v3).
    /// </summary>
    protected override void RefusePickedVariable(WiredVariableSnapshot picked)
    {
        if (picked.Flags.Has(WiredVariableFlags.RequiresExecutionContext))
            throw new WiredSaveRefusedException(
                WiredSaveErrors.VARIABLE_REQUIRES_EXECUTION_CONTEXT
            );
    }

    public override bool TryGetValue(in WiredVariableKey key, out WiredVariableValue value)
    {
        value = WiredVariableValue.Default;

        var source = GetSource();

        return source is not null
            && CanBind(key)
            && source.TryGetValue(Forward(source, key), out value);
    }

    public override Task<bool> GiveValueAsync(
        WiredVariableKey key,
        WiredVariableValue value,
        bool replace = false
    )
    {
        var source = GetSource();

        return source is null || !CanBind(key)
            ? Task.FromResult(false)
            : source.GiveValueAsync(Forward(source, key), value, replace);
    }

    public override Task<bool> SetValueAsync(
        IWiredExecutionContext ctx,
        WiredVariableKey key,
        WiredVariableValue value
    )
    {
        var source = GetSource();

        return source is null || !CanBind(key)
            ? Task.FromResult(false)
            : source.SetValueAsync(ctx, Forward(source, key), value);
    }

    public override bool RemoveValue(WiredVariableKey key)
    {
        var source = GetSource();

        return source is not null && CanBind(key) && source.RemoveValue(Forward(source, key));
    }

    /// <summary>
    /// The labels of a Text Connector on the echo's own tile, which is how the Wired Faculty's
    /// "Echo to show the user's direction" (06/03/2025) names a value; the source's own labels
    /// without one.
    /// </summary>
    public override Dictionary<WiredVariableValue, string> GetTextConnectors()
    {
        var own = base.GetTextConnectors();

        return own.Count > 0 ? own : GetSource()?.GetVarSnapshot().TextConnectors ?? [];
    }

    /// <summary>A Text Connector on the echo's own tile, else whatever the source has.</summary>
    public override bool HasTextConnector() =>
        base.HasTextConnector()
        || (GetSource()?.GetVarSnapshot().Flags.Has(WiredVariableFlags.HasTextConnector) ?? false);

    /// <summary>The fallback of a Text Connector on the echo's own tile, else the source's.</summary>
    public override string? GetTextConnectorFallback() =>
        base.GetTextConnectorFallback() ?? GetSource()?.GetVarSnapshot().TextConnectorFallback;

    /// <summary>The id of the variable mirrored, as saved; null when none is picked.</summary>
    public WiredVariableId? SourceId =>
        _wiredData?.VariableIds is [var saved, ..] && WiredVariableId.TryParse(saved, out var id)
            ? id
            : null;

    // The source keeps the values: a store of the echo's own took writes nobody reads, and had an
    // echo of a shared variable offered to other rooms as a shared variable itself.
    protected override bool KeepsOwnValues => false;

    // Nor a pointer, which a save refuses (RefusePickedVariable) but a stored or imported box may
    // still name: one pointing back at this echo would read the other without end.
    private IWiredVariable? GetSource()
    {
        var source = GetVariable(0);

        return source is WiredVariableEcho or WiredVariablePointer ? null : source;
    }

    private static WiredVariableKey Forward(IWiredVariable source, WiredVariableKey key) =>
        new(source.GetVarSnapshot().VariableId, key.TargetType, key.TargetId);
}

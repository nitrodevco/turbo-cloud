using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Variables;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Storage;
using Turbo.Rooms.Wired.Variables;

namespace Turbo.Rooms.Grains.Systems;

public sealed partial class RoomWiredSystem : IRoomPickupLimit
{
    private readonly HashSet<int> _dirtyVariableBoxIds = [];
    private readonly Dictionary<int, WiredVariableId> _variableIdBoxId = [];
    private readonly Dictionary<WiredVariableId, IWiredVariable> _variableById = [];
    private readonly Dictionary<int, List<WiredVariableId>> _subVariableIdsByBoxId = [];
    private readonly FurnitureActiveStore _furnitureActiveStore = new(roomGrain._time);
    private readonly PlayerActiveStore _playerActiveStore = new(roomGrain._time);
    private readonly RoomActiveStore _roomActiveStore = new(roomGrain._time);
    private WiredVariablesSnapshot? _variablesSnapshot = null;

    /// <summary>
    /// The hash of every variable as they are now. A box editor carries it, and the client asks
    /// for the list again only when it differs from the one it holds, so it must never lag a
    /// variable box saved since the list was last sent.
    /// </summary>
    public WiredVariableHash AllVariablesHash => CurrentVariablesSnapshot().AllVariablesHash;

    /// <summary>
    /// A variable box takes every value it stored with it, so only the room's owner and the box's
    /// own may pick it up, whatever else they may pick up: a room admin who could pick up borrowed
    /// furni was refused 8 variables with <c>furni_placement_error</c>
    /// <c>room.error.variable_permissions</c>. The room clearing itself always may.
    /// </summary>
    public async Task<string?> GetPickUpRefusalAsync(ActionContext ctx, IRoomItem item) =>
        item.Logic is FurnitureWiredVariableLogic
        && ctx.Origin != ActionOrigin.System
        && item.OwnerId != ctx.PlayerId
        && !await SecurityModule.GetIsRoomOwnerAsync(ctx)
            ? FurniturePlacementNotifications.VARIABLE_PERMISSIONS_MESSAGE
            : null;

    public IWiredVariable? GetVariableById(WiredVariableId id) =>
        _variableById.GetValueOrDefault(id);

    public IEnumerable<IWiredVariable> GetAllVariables() => _variableById.Values;

    /// <summary>
    /// The context variable values of the wired execution running now (<see cref="Turbo.Rooms.Wired.WiredContext.ContextValues"/>):
    /// set while a stack's selectors, conditions and addons run and while each of its actions runs,
    /// null between them, so a context variable holds nothing outside a wired execution.
    /// </summary>
    private KeyValueStore? _contextValues;

    /// <summary>
    /// The wired execution running now, set and cleared with <see cref="_contextValues"/>: what
    /// the internal context variables (<c>@selector_furni_count</c>, <c>@event.chat.type</c>, ...) read.
    /// </summary>
    private WiredRunningExecution? _running;

    /// <summary>The wired execution running now, null outside one.</summary>
    public WiredRunningExecution? CurrentExecution => _running;

    /// <summary>The context values a signal or stack call carries to the stacks it starts.</summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<
        RoomEvent,
        KeyValueStore
    > _contextValuesByEvent = [];

    /// <summary>
    /// Lets the stacks a signal or a stack call starts use <paramref name="values"/>: each works in
    /// a scope inside them, sharing the sender's context variables until it gives its own
    /// (<see cref="KeyValueStore.Parent"/>).
    /// </summary>
    public void CarryContextValues(RoomEvent evt, KeyValueStore values) =>
        _contextValuesByEvent.AddOrUpdate(evt, values);

    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<
        RoomEvent,
        Dictionary<string, string>
    > _placeholdersByEvent = [];

    /// <summary>Lets the stacks a signal or a stack call starts use the sender's placeholders.</summary>
    public void CarryPlaceholders(RoomEvent evt, Dictionary<string, string> placeholders) =>
        _placeholdersByEvent.AddOrUpdate(evt, placeholders);

    private Dictionary<string, string> PlaceholdersFor(RoomEvent evt) =>
        _placeholdersByEvent.TryGetValue(evt, out var placeholders)
            ? new(placeholders, System.StringComparer.Ordinal)
            : [];

    /// <summary>A scope inside what <paramref name="evt"/> carries, or an empty context.</summary>
    private KeyValueStore ContextValuesFor(RoomEvent evt) =>
        _contextValuesByEvent.TryGetValue(evt, out var values)
            ? values.CreateChild()
            : new KeyValueStore { Clock = _roomGrain._time };

    /// <summary>
    /// The room-active store the key's holder keeps its values in; one is made for a holder that
    /// has none only when <paramref name="create"/> asks (<see cref="ActiveStore.TryGetStore"/>).
    /// </summary>
    public bool TryGetStoreForKey(WiredVariableKey key, bool create, out KeyValueStore? store)
    {
        store = null;

        return key.TargetType switch
        {
            WiredVariableTargetType.Furni => _furnitureActiveStore.TryGetStore(
                key,
                create,
                out store
            ),
            WiredVariableTargetType.User => _playerActiveStore.TryGetStore(key, create, out store),
            WiredVariableTargetType.Global => _roomActiveStore.TryGetStore(key, create, out store),
            WiredVariableTargetType.Context => (store = _contextValues) is not null,
            _ => false,
        };
    }

    public Task<WiredVariablesSnapshot> GetWiredVariablesSnapshotAsync(CancellationToken ct) =>
        Task.FromResult(CurrentVariablesSnapshot());

    private WiredVariablesSnapshot CurrentVariablesSnapshot()
    {
        // Every smart variable is listed, invisible while nothing of its kind is in the room: the
        // list is described again whenever which of them are present changes.
        var present = PresentSmartVariables();

        if (_variablesSnapshot is null || !present.SetEquals(_presentSmartVariables))
        {
            foreach (var smart in _variableById.Values.OfType<IWiredSmartVariable>())
                smart.RefreshPresence();

            _presentSmartVariables = present;
            _variablesSnapshot = BuildVariablesSnapshot();
        }

        return _variablesSnapshot;
    }

    private HashSet<WiredVariableId> _presentSmartVariables = [];

    private HashSet<WiredVariableId> PresentSmartVariables() =>
        [
            .. _variableById
                .Where(entry => entry.Value is IWiredSmartVariable smart && smart.IsPresent())
                .Select(entry => entry.Key),
        ];

    public Task<
        List<(WiredVariableId id, WiredVariableValue value)>
    > GetAllVariablesForBindingAsync(WiredVariableBinding binding, CancellationToken ct)
    {
        var variableValues = new List<(WiredVariableId id, WiredVariableValue value)>();
        var targetId = binding.TargetId;

        foreach (var (id, variable) in _variableById)
        {
            var key = new WiredVariableKey(id, binding.TargetType, targetId);

            if (!variable.TryGetValue(key, out var value))
                continue;

            variableValues.Add((id, value));
        }

        return Task.FromResult(variableValues);
    }

    /// <summary>
    /// Every furni or user holding a value for a variable, as the wired menu lists them. Users
    /// are reported by room index. Null for an unknown variable.
    /// </summary>
    public WiredVariableInfoAndHoldersSnapshot? GetVariableHolders(WiredVariableId variableId)
    {
        var variable = GetVariableById(variableId);

        if (variable is null)
            return null;

        var snapshot = variable.GetVarSnapshot();
        var holders = new List<(int objectId, int value)>();

        foreach (var targetId in GetLiveTargetIds(snapshot.TargetType))
        {
            var key = new WiredVariableKey(variableId, snapshot.TargetType, targetId);

            if (!variable.TryGetValue(key, out var value))
                continue;

            // The highlighter reads a negative furni id as a wall item.
            var holderId =
                snapshot.TargetType == WiredVariableTargetType.Furni
                && FurniModule.TryGetItem(targetId, out var item)
                    ? WiredFurniIds.ToClient(item)
                    : targetId;

            holders.Add((holderId, value.ToClient()));
        }

        return new WiredVariableInfoAndHoldersSnapshot
        {
            ContextType = WiredContextType.VariableInfoAndValue,
            Variable = snapshot,
            Holders = holders,
        };
    }

    /// <summary>
    /// The wired menu's inspection tab edits, gives or takes away a variable on one furni or
    /// user. The flags asked for are the ones the client checks before it offers each button;
    /// the client is not trusted to have checked them.
    /// </summary>
    /// <summary>
    /// Where the variable changes made right now come from: wired in this room, unless the
    /// inspection tool or Variable Management is making them (<see cref="WiredVariableChangedEvent.Origin"/>).
    /// </summary>
    public WiredVariableChangeOriginType ChangeOrigin { get; internal set; }

    public async Task<bool> ApplyVariableMenuOperationAsync(
        WiredVariableBinding binding,
        WiredVariableId variableId,
        WiredVariableMenuOperationType operation,
        WiredVariableValue value,
        CancellationToken ct
    )
    {
        ChangeOrigin = WiredVariableChangeOriginType.Inspection;

        try
        {
            return await ApplyVariableMenuOperationCoreAsync(
                binding,
                variableId,
                operation,
                value,
                ct
            );
        }
        finally
        {
            ChangeOrigin = WiredVariableChangeOriginType.ThisRoom;
        }
    }

    private async Task<bool> ApplyVariableMenuOperationCoreAsync(
        WiredVariableBinding binding,
        WiredVariableId variableId,
        WiredVariableMenuOperationType operation,
        WiredVariableValue value,
        CancellationToken ct
    )
    {
        var variable = GetVariableById(variableId);

        // Only on a furni or user that is in the room right now: the target id comes from the
        // client, and an unchecked one would let values pile up under ids that belong to
        // nothing here.
        if (variable is null || !IsLiveTarget(binding))
            return false;

        var flags = variable.GetVarSnapshot().Flags;
        var key = new WiredVariableKey(variableId, binding.TargetType, binding.TargetId);

        switch (operation)
        {
            case WiredVariableMenuOperationType.SetValue:
                if (
                    !flags.Has(WiredVariableFlags.HasValue)
                    || !flags.Has(WiredVariableFlags.CanWriteValue)
                )
                    return false;

                var ctx = new WiredExecutionContext(_roomGrain) { CancellationToken = ct };

                if (!await variable.SetValueAsync(ctx, key, value))
                    return false;

                // A furni or user moved by writing its position goes out the way a wired move
                // does, in the movement packet the context collects, or nobody sees it move
                // until they enter the room again.
                FlushWiredContext(ctx);

                return true;
            case WiredVariableMenuOperationType.Create:
                if (!flags.Has(WiredVariableFlags.CanCreateAndDelete))
                    return false;

                // A variable without a value is only held or not: it keeps -1, not the number
                // that came along (FurnitureWiredVariableLogic.Given).
                return await variable.GiveValueAsync(key, value);
            case WiredVariableMenuOperationType.Delete:
                return flags.Has(WiredVariableFlags.CanCreateAndDelete)
                    && variable.RemoveValue(key);
            default:
                return false;
        }
    }

    /// <summary>
    /// What an add-on stores before its stack's effects run (the word a capturer read, a
    /// scanner's count): changed where <paramref name="key"/> holds the variable, given where it
    /// does not. It asks the flags an effect's editor asks before it offers the variable -
    /// a variable with no value takes no number, one that cannot be written is not changed and
    /// one that cannot be created is not given - and what the write moved goes out as an
    /// action's moves do: a capture into <c>@position</c> moved a furni the room was never told
    /// about.
    /// </summary>
    public async Task<bool> StoreValueAsync(
        IWiredVariable variable,
        WiredVariableKey key,
        WiredVariableValue value,
        CancellationToken ct
    )
    {
        var flags = variable.GetVarSnapshot().Flags;

        if (!flags.Has(WiredVariableFlags.HasValue))
            return false;

        if (!variable.TryGetValue(key, out _))
            return flags.Has(WiredVariableFlags.CanCreateAndDelete)
                && await variable.GiveValueAsync(key, value, true);

        if (!flags.Has(WiredVariableFlags.CanWriteValue))
            return false;

        var ctx = new WiredExecutionContext(_roomGrain) { CancellationToken = ct };

        if (!await variable.SetValueAsync(ctx, key, value))
            return false;

        FlushWiredContext(ctx);

        return true;
    }

    /// <summary>
    /// The overview tab's "delete" on a variable: it is taken from everyone and everything that
    /// holds it, whether or not they are in the room. The client offers this for a stored furni
    /// or user variable only, and that is all a box can do it for: only a stored variable keeps
    /// its own list of holders.
    /// </summary>
    public int RemoveVariableFromAllHolders(WiredVariableId variableId)
    {
        ChangeOrigin = WiredVariableChangeOriginType.External;

        try
        {
            return
                GetVariableById(variableId) is FurnitureWiredVariableLogic box
                && box.GetVarSnapshot().Flags.Has(WiredVariableFlags.CanCreateAndDelete)
                && box.GetVarSnapshot().TargetType
                    is WiredVariableTargetType.Furni
                        or WiredVariableTargetType.User
                ? box.RemoveAllValues()
                : 0;
        }
        finally
        {
            ChangeOrigin = WiredVariableChangeOriginType.ThisRoom;
        }
    }

    // The permanent variable boxes whose store changed in the execution running now.
    private readonly HashSet<FurnitureWiredVariableLogic> _unsavedStorage = [];

    /// <summary>
    /// A permanent variable's store changed. The store is one extra data section, serialized
    /// whole (every holder it ever had, values and times), so it is written once when the
    /// execution that changed it ends rather than on each write: a stack changing the variable
    /// on fifty users serialized it fifty times. Outside an execution (the wired menu, the Web
    /// API) it is written at once.
    /// </summary>
    public void StorageChanged(FurnitureWiredVariableLogic box)
    {
        if (_execution is null)
            box.WriteStorage();
        else
            _unsavedStorage.Add(box);
    }

    public void DiscardUnsavedStorage(FurnitureWiredVariableLogic box) =>
        _unsavedStorage.Remove(box);

    private void WriteUnsavedStorage()
    {
        if (_unsavedStorage.Count == 0)
            return;

        foreach (var box in _unsavedStorage)
            box.WriteStorage();

        _unsavedStorage.Clear();
    }

    /// <summary>
    /// A variable box was picked up: what it created goes with it, on every furni and user and
    /// on the room. The values a variable holds while the room is active live in the stores
    /// here, not in the box, and outlived it: the same box put down again found them all.
    /// </summary>
    public void ForgetVariableValues(WiredVariableId variableId)
    {
        _furnitureActiveStore.RemoveVariable(variableId);
        _playerActiveStore.RemoveVariable(variableId);
        _roomActiveStore.RemoveVariable(variableId);
    }

    /// <summary>
    /// A furni taken out of the room loses every furni variable it held, permanent ones too: a
    /// chest given a variable available while the room is active and a permanent one, picked up
    /// to the inventory and placed again, held neither (official client capture 2026-10-24,
    /// WIN63-202610201032, explore 17-45-05 / 17-45-29, wired matrix action.39.B3, 2/2). A
    /// temporary or borrowed one's id is handed out again, and the next furni to get it would
    /// otherwise inherit them. Only a pickup takes them: a furni also detaches when its plugin
    /// reloads and when it fails to load, and it is still the room's then.
    /// </summary>
    private void ForgetFurniValues(RoomObjectId objectId)
    {
        foreach (var variable in _variableById.Values)
        {
            var snapshot = variable.GetVarSnapshot();

            if (snapshot.TargetType == WiredVariableTargetType.Furni)
                variable.RemoveValue(
                    new WiredVariableKey(
                        snapshot.VariableId,
                        WiredVariableTargetType.Furni,
                        objectId.Value
                    )
                );
        }
    }

    /// <summary>
    /// Everything in the room a variable of this kind can be held by, under the id its value is
    /// stored by: each furni by object id, each avatar by room index (players, pets and bots
    /// alike, as every user variable is keyed), and the single id 0 for the room and the
    /// context. The one enumeration; the holder list, the "with variable" selectors and the
    /// menu's liveness check all go through it, so none can key users another way.
    /// </summary>
    public IEnumerable<int> GetLiveTargetIds(WiredVariableTargetType targetType) =>
        targetType switch
        {
            WiredVariableTargetType.Furni => FurniModule.Items.Select(x => x.ObjectId.Value),
            WiredVariableTargetType.User => AvatarModule.Avatars.Select(x => x.ObjectId.Value),
            _ => [0],
        };

    /// <summary>
    /// Whether a variable target is in the room right now: a furni or user by object id; the room
    /// and the context always are.
    /// </summary>
    public bool IsLiveVariableTarget(WiredVariableBinding binding) => IsLiveTarget(binding);

    private bool IsLiveTarget(WiredVariableBinding binding) =>
        binding.TargetType switch
        {
            WiredVariableTargetType.User => AvatarModule.TryGetAvatar(binding.TargetId, out _),
            WiredVariableTargetType.Furni => FurniModule.HasItem(binding.TargetId),
            WiredVariableTargetType.Global or WiredVariableTargetType.Context => true,
            _ => false,
        };

    private async Task ProcessInternalVariablesAsync(long now, CancellationToken ct)
    {
        var variables = _roomGrain
            ._wiredVariablesProvider.BuildVariablesForRoom(_roomGrain)
            .ToList();

        // The names some variables show beside their values are hotel texts: each family they
        // name is read, and only it, before any is described.
        foreach (
            var family in variables
                .OfType<WiredInternalVariable>()
                .Where(x => x.TextPrefix is not null)
                .GroupBy(x => x.TextPrefix!, System.StringComparer.Ordinal)
        )
        {
            var texts = await _roomGrain._hotelTextProvider.GetTextsByPrefixAsync(family.Key, ct);

            foreach (var variable in family)
                variable.UseTexts(texts);
        }

        foreach (var variable in variables)
            ProcessVariable(variable);
    }

    internal async Task ProcessVariableBoxesAsync(long now, CancellationToken ct)
    {
        if (_dirtyVariableBoxIds.Count == 0)
            return;

        // An echo describes itself from its source, and an add-on from the variable on its tile, so
        // an echo comes after every other box and what stands on it after the echo. Loaded before
        // its source, an echo had no kind and answered nothing until it was saved again.
        var dirtyVariableBoxIds = _dirtyVariableBoxIds.OrderBy(DescriptionOrder).ToList();

        _dirtyVariableBoxIds.Clear();

        // As they were described before this pass: a box picked up is in neither list after it.
        var changed = new HashSet<IWiredVariable>(ReferenceEqualityComparer.Instance);
        var changedIds = new HashSet<WiredVariableId>();

        foreach (var boxId in dirtyVariableBoxIds)
            NoteVariableOfBox(boxId, changed, changedIds);

        foreach (var boxId in dirtyVariableBoxIds)
            await TryProcessVariableBoxAsync(boxId, ct);

        foreach (var boxId in dirtyVariableBoxIds)
            NoteVariableOfBox(boxId, changed, changedIds);

        foreach (var boxId in DependentBoxIds(dirtyVariableBoxIds, changed, changedIds))
            await TryProcessVariableBoxAsync(boxId, ct);

        _variablesSnapshot = null;
    }

    private int DescriptionOrder(int boxId)
    {
        if (!FurniModule.TryGetFloorItem(boxId, out var item))
            return 0;

        return item.Logic switch
        {
            WiredVariableEcho => 1,
            IWiredSubVariableProvider
                when FurniModule
                    .GetFloorItemsOnTile(MapModule.ToIdx(item.X, item.Y))
                    .Any(x => x.Logic is WiredVariableEcho) => 2,
            _ => 0,
        };
    }

    /// <summary>
    /// One box that fails to load (a From Another Room whose room is gone) is logged and left out,
    /// as a stack's box is: the throw took every variable box after it out of the room.
    /// </summary>
    private async Task TryProcessVariableBoxAsync(int boxId, CancellationToken ct)
    {
        try
        {
            await ProcessVariableBoxAsync(boxId, ct);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(
                ex,
                "Failed to load wired variable box {ObjectId} in room {RoomId}",
                boxId,
                _roomGrain.RoomId
            );
        }
    }

    private void NoteVariableOfBox(
        int boxId,
        HashSet<IWiredVariable> variables,
        HashSet<WiredVariableId> variableIds
    )
    {
        if (
            !_variableIdBoxId.TryGetValue(boxId, out var variableId)
            || !_variableById.TryGetValue(variableId, out var variable)
        )
            return;

        variables.Add(variable);
        variableIds.Add(variableId);
    }

    /// <summary>
    /// The boxes that describe themselves from a variable box that was just described again, and
    /// are not among <paramref name="processed"/>: a sub-variable add-on whose variables hang on
    /// it or that stands on its tile, and an echo of it. A variable box renamed, moved or picked
    /// up was rebuilt alone, so a level-up or time add-on kept its <c>name.*</c> variables on a
    /// box that had gone, made none when a box was put onto its tile, and an echo kept the
    /// description it took from the box as it was.
    /// </summary>
    private List<int> DependentBoxIds(
        List<int> processed,
        HashSet<IWiredVariable> changed,
        HashSet<WiredVariableId> changedIds
    )
    {
        var dependents = new HashSet<int>();

        foreach (var (boxId, subIds) in _subVariableIdsByBoxId)
        {
            if (
                subIds.Any(subId =>
                    _variableById.TryGetValue(subId, out var found)
                    && found is WiredSubVariable sub
                    && changed.Contains(sub.Parent)
                )
            )
                dependents.Add(boxId);
        }

        foreach (var (boxId, variableId) in _variableIdBoxId)
        {
            if (
                _variableById.TryGetValue(variableId, out var found)
                && found is WiredVariableEcho echo
                && echo.SourceId is { } sourceId
                && changedIds.Contains(sourceId)
            )
                dependents.Add(boxId);
        }

        foreach (var boxId in processed)
        {
            if (
                !FurniModule.TryGetFloorItem(boxId, out var item)
                || item.Logic is not FurnitureWiredVariableLogic
            )
                continue;

            foreach (
                var neighbour in FurniModule.GetFloorItemsOnTile(MapModule.ToIdx(item.X, item.Y))
            )
            {
                if (neighbour.Logic is IWiredSubVariableProvider)
                    dependents.Add(neighbour.ObjectId.Value);
            }
        }

        dependents.ExceptWith(processed);

        return [.. dependents];
    }

    private async Task ProcessVariableBoxAsync(int boxId, CancellationToken ct)
    {
        RemoveVariableBox(boxId);

        if (!FurniModule.TryGetItem(boxId, out var item))
            return;

        switch (item.Logic)
        {
            case FurnitureWiredVariableLogic variable:
            {
                await variable.LoadWiredAsync(ct);

                if (!ProcessVariable(variable))
                    return;

                var snapshot = variable.GetVarSnapshot();

                _variableIdBoxId[boxId] = snapshot.VariableId;

                // The subvariable creators an import add-on takes over make theirs on this box.
                if (variable is WiredVariableReference reference)
                    ProcessSubVariables(
                        boxId,
                        reference.ImportedAddons.OfType<IWiredSubVariableProvider>()
                    );

                break;
            }
            case IWiredSubVariableProvider provider:
            {
                await provider.LoadWiredAsync(ct);

                ProcessSubVariables(boxId, [provider]);

                break;
            }
        }
    }

    private void ProcessSubVariables(int boxId, IEnumerable<IWiredSubVariableProvider> providers)
    {
        var ids = new List<WiredVariableId>();

        foreach (var subVariable in providers.SelectMany(x => x.GetSubVariables()))
        {
            if (!ProcessVariable(subVariable))
                continue;

            ids.Add(subVariable.GetVarSnapshot().VariableId);
        }

        if (ids.Count > 0)
            _subVariableIdsByBoxId[boxId] = ids;
    }

    private bool ProcessVariable(IWiredVariable variable)
    {
        var snapshot = variable.GetVarSnapshot();

        if (string.IsNullOrWhiteSpace(snapshot.VariableName))
            return false;

        _variableById[snapshot.VariableId] = variable;

        return true;
    }

    private void RemoveVariableBox(int boxId)
    {
        if (_variableIdBoxId.TryGetValue(boxId, out var variableId))
        {
            _variableIdBoxId.Remove(boxId);
            _variableById.Remove(variableId);
        }

        if (_subVariableIdsByBoxId.TryGetValue(boxId, out var subIds))
        {
            _subVariableIdsByBoxId.Remove(boxId);

            foreach (var subId in subIds)
                _variableById.Remove(subId);
        }
    }

    private WiredVariablesSnapshot BuildVariablesSnapshot()
    {
        var hashes = new List<WiredVariableHash>();
        var snapshots = new List<WiredVariableSnapshot>(_variableById.Count);

        foreach (var variable in _variableById.Values)
        {
            var snapshot = variable.GetVarSnapshot();

            hashes.Add(snapshot.VariableHash);
            snapshots.Add(snapshot);
        }

        return new WiredVariablesSnapshot()
        {
            AllVariablesHash = WiredVariableHashBuilder.HashFromHashes(hashes),
            Variables = snapshots,
        };
    }
}

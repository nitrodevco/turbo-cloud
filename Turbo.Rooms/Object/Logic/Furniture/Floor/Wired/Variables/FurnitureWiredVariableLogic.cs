using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Storage;
using Turbo.Rooms.Wired.Variables;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Variables;

public abstract class FurnitureWiredVariableLogic
    : FurnitureWiredLogic,
        IWiredVariable,
        IWiredVariableStore
{
    public override WiredType WiredType => WiredType.Variable;

    protected readonly WiredVariableId _variableId;

    protected virtual WiredVariableType VariableType => WiredVariableType.Created;
    protected abstract WiredVariableTargetType TargetType { get; }
    protected abstract WiredAvailabilityType AvailabilityType { get; }

    /// <summary>
    /// Index of the availability choice in the box's int params, or null when the box has a
    /// fixed availability the player cannot change.
    /// </summary>
    protected virtual int? AvailabilityParamIndex => null;

    /// <summary>
    /// Whether a permanent variable's values are kept in this box; false for one that only passes
    /// on what another variable holds.
    /// </summary>
    protected virtual bool KeepsOwnValues => true;

    /// <summary>
    /// The name is the variable's, stored trimmed, in lower case and with "_" for a space, then
    /// refused rather than cut unless it is 1 to 40 letters, digits and
    /// "_" (<see cref="WiredNameRules"/>; Habbo answers an empty name with
    /// <c>wiredfurni.error.variables.name_length</c>, official client capture
    /// session-20261012-102507 and -181511), and not one another variable of this room already
    /// goes by (Habbo refuses a furni variable named like a context one with
    /// <c>name_uniq</c>, official client capture 2026-10-11). Turning a box permanent consumes
    /// one of the room's permanent variable slots for its target type, so the switch is refused
    /// once the configured cap is reached, with the text Habbo sends for it
    /// (<c>permanent_limit</c>, official client capture 2026-10-11). "Permanent, shared" is for
    /// the room's owner only (<c>shared_var_own_room</c>, "You can only set up shared variables in
    /// your own room."); an availability the box's editor does not offer is refused with
    /// <c>invalid_availability</c> by its param rule. Only the box's owner or the room's owner
    /// may change a variable (<c>permissions.2</c>, "Only the owner of this wired variable or room
    /// owner has the permission to make this change."), unless
    /// <see cref="Configuration.WiredConfig.VariableBoxOwnersOnly"/> is off.
    /// </summary>
    public override async Task<bool> ApplyWiredUpdateAsync(
        ActionContext ctx,
        UpdateWiredMessage update,
        CancellationToken ct
    )
    {
        if (
            WiredConfig.VariableBoxOwnersOnly
            && ctx.Origin != ActionOrigin.System
            && ctx.PlayerId != _ctx.RoomObject.OwnerId
            && !await SecurityModule.GetIsRoomOwnerAsync(ctx)
        )
            throw new WiredSaveRefusedException(WiredSaveErrors.VARIABLE_OWNER_OR_ROOM_OWNER_ONLY);

        var name = WiredNameRules.NormalizeVariableName(VariableNameOf(update.StringParam));

        update = update with { StringParam = WithVariableName(update.StringParam, name) };

        if (!WiredNameRules.HasValidVariableLength(name))
            throw new WiredSaveRefusedException(WiredSaveErrors.VARIABLE_NAME_LENGTH);

        if (!WiredNameRules.HasValidSyntax(name))
            throw new WiredSaveRefusedException(WiredSaveErrors.VARIABLE_NAME_SYNTAX);

        if (IsNameTaken(name))
            throw new WiredSaveRefusedException(WiredSaveErrors.VARIABLE_NAME_UNIQUE);

        var availability =
            AvailabilityParamIndex is int index && index < update.IntParams.Count
                ? (WiredAvailabilityType?)update.IntParams[index]
                : null;

        if (
            availability == WiredAvailabilityType.Shared
            && GetIntParamRules()[AvailabilityParamIndex!.Value].IsValid((int)availability)
            && ctx.Origin != ActionOrigin.System
            && !await SecurityModule.GetIsRoomOwnerAsync(ctx)
        )
            throw new WiredSaveRefusedException(WiredSaveErrors.VARIABLE_SHARED_OWN_ROOM);

        if (
            availability?.IsPermanent() == true
            && !GetVarSnapshot().AvailabilityType.IsPermanent()
            && await WiredSystem.IsPermanentVariableCapReachedAsync(TargetType, ct)
        )
            throw new WiredSaveRefusedException(WiredSaveErrors.VARIABLE_PERMANENT_LIMIT);

        if (
            update.VariableIds is [var pickedId, ..]
            && WiredVariableId.TryParse(pickedId, out var id)
            && WiredSystem.GetVariableById(id) is { } picked
        )
            RefusePickedVariable(picked.GetVarSnapshot());

        return await base.ApplyWiredUpdateAsync(ctx, update, ct);
    }

    /// <summary>
    /// Throws <see cref="WiredSaveRefusedException"/> for a variable this box may not be built
    /// on, the first one a save picks; a box that picks none takes any.
    /// </summary>
    protected virtual void RefusePickedVariable(WiredVariableSnapshot picked) { }

    /// <summary>
    /// The variable's name in a box's string param. For most boxes the whole param; a box that
    /// saves more after the name (the daily task's "name	code") returns only the name.
    /// </summary>
    protected virtual string VariableNameOf(string? stringParam) => stringParam ?? string.Empty;

    /// <summary>The string param with its name part replaced by <paramref name="name"/>.</summary>
    protected virtual string WithVariableName(string? stringParam, string name) => name;

    /// <summary>
    /// Whether another variable box in this room has the name, whatever its target, in any case
    /// (official client capture 2026-10-24, wired matrix variable.0-3.E9 / 7.E9: a room variable's
    /// name refused for a furni, user, context and echo variable, "W6_OK" refused next to "w6_ok").
    /// </summary>
    private bool IsNameTaken(string name) =>
        FurniModule
            .LogicsOf<FurnitureWiredVariableLogic>()
            .Any(other =>
                !ReferenceEquals(other, this)
                && string.Equals(
                    other.VariableNameOf(other._wiredData?.StringParam),
                    name,
                    System.StringComparison.OrdinalIgnoreCase
                )
            );

    protected virtual WiredVariableFlags Flags => WiredVariableFlags.None;

    /// <summary>
    /// What a variable a box makes gains by carrying a value: it can be written, and it tells
    /// when it was last written (the flags of one without a value say only when it was made).
    /// </summary>
    protected static WiredVariableFlags ValueFlags(bool hasValue) =>
        hasValue
            ? WiredVariableFlags.HasValue
                | WiredVariableFlags.CanWriteValue
                | WiredVariableFlags.CanReadLastUpdateTime
            : WiredVariableFlags.None;

    private void Flash(int first, int second) =>
        FlashWithinAsync(first, second)
            .LogAndForget(Logger, "flash a wired box in room {RoomId}", _roomGrain.RoomId);

    protected KeyValueStore? _storage = null;
    protected WiredVariableSnapshot? _varSnapshot;

    public FurnitureWiredVariableLogic(
        IStuffDataFactory stuffDataFactory,
        IRoomFloorItemContext ctx
    )
        : base(stuffDataFactory, ctx)
    {
        _variableId = WiredVariableId.OfBox(ctx.ObjectId.Value);
    }

    public virtual bool CanBind(in WiredVariableKey key)
    {
        var snapshot = GetVarSnapshot();

        return key.VariableId == snapshot.VariableId && key.TargetType == snapshot.TargetType;
    }

    public virtual bool TryGetValue(in WiredVariableKey key, out WiredVariableValue value)
    {
        value = WiredVariableValue.Default;

        if (!CanBind(key) || !TryGetStore(key, out var store, out var storedKey) || store is null)
            return false;

        // A global always holds its value: 0 until something changes it.
        return store.TryGetValue(storedKey, out value) || HoldsByDefault(key);
    }

    /// <summary>
    /// A global variable has no holders to give it to: the room holds it from the moment the box
    /// is placed (<see cref="WiredVariableFlags.AlwaysAvailable"/>), at 0, and a change to it
    /// always has something to change.
    /// </summary>
    private bool HoldsByDefault(in WiredVariableKey key) =>
        key.TargetType == WiredVariableTargetType.Global
        && GetVarSnapshot().Flags.Has(WiredVariableFlags.AlwaysAvailable);

    public virtual Task<bool> GiveValueAsync(
        WiredVariableKey key,
        WiredVariableValue value,
        bool replace = false
    )
    {
        var snapshot = GetVarSnapshot();

        // A delayed give whose selected user left the room gives nothing, yet the box flashes as
        // for a give (official client capture 2026-10-24T18-17-45, wired matrix action.39.B2,
        // 2/2); Change and Remove on a leaver do not flash (action.40.B2, 2/2).
        if (
            key.TargetType == WiredVariableTargetType.User
            && snapshot.Flags.Has(WiredVariableFlags.CanCreateAndDelete)
            && CanBind(key)
            && !WiredSystem.TryGetAvatarOrLeaver(RoomObjectId.Parse(key.TargetId), out _)
        )
        {
            Flash(6, 7);

            return Task.FromResult(false);
        }

        if (
            !snapshot.Flags.Has(WiredVariableFlags.CanCreateAndDelete)
            || !CanBind(key)
            || !TryGetStore(key, out var store, out var storedKey, create: true)
            || store is null
            || (store.ContainsKey(storedKey) && !replace)
        )
            return Task.FromResult(false);

        if (!store.ContainsKey(storedKey) && RefusesAsFull(key))
            return Task.FromResult(false);

        return GiveAndNotifyAsync(store, key, storedKey, value, replace);
    }

    /// <summary>
    /// Whether a holder that does not hold this variable yet may not be given it, and the
    /// TOO_MANY_VARIABLES error recorded for it. Every give asks, whichever box keeps the value:
    /// From Another Room gave without asking.
    /// </summary>
    protected bool RefusesAsFull(in WiredVariableKey key)
    {
        var (targetType, targetId) = (key.TargetType, key.TargetId);

        return targetType is WiredVariableTargetType.User or WiredVariableTargetType.Furni
            && RefusesAsFull(box =>
            {
                var snapshot = box.GetVarSnapshot();

                return snapshot.TargetType == targetType
                    && box.TryGetValue(
                        new WiredVariableKey(snapshot.VariableId, targetType, targetId),
                        out _
                    );
            });
    }

    private bool RefusesAsFull(Func<FurnitureWiredVariableLogic, bool> isHeld)
    {
        if (!IsHolderFull(isHeld))
            return false;

        WiredMonitorSystem.RecordError(WiredErrorKind.TooManyVariables, NowMs());

        return true;
    }

    /// <summary>
    /// Whether the user or furni already holds as many created variables as one may
    /// (TOO_MANY_VARIABLES: "The limit for variables per furni/user was reached!").
    /// </summary>
    private bool IsHolderFull(Func<FurnitureWiredVariableLogic, bool> isHeld)
    {
        var max = WiredConfig.MaxVariablesPerHolder;

        if (max <= 0)
            return false;

        var held = 0;

        foreach (var variable in WiredSystem.GetAllVariables())
        {
            if (
                variable is FurnitureWiredVariableLogic created
                && created.GetVarSnapshot().Flags.Has(WiredVariableFlags.CanCreateAndDelete)
                && isHeld(created)
                && ++held >= max
            )
                return true;
        }

        return false;
    }

    public virtual Task<bool> SetValueAsync(
        IWiredExecutionContext ctx,
        WiredVariableKey key,
        WiredVariableValue value
    )
    {
        if (!TryGetStore(key, out var store, out var storedKey) || store is null)
            return Task.FromResult(false);

        if (!store.ContainsKey(storedKey))
        {
            if (!HoldsByDefault(key))
                return Task.FromResult(false);

            return SetDefaultHeldAsync(store, ctx, key, storedKey, value);
        }

        return SetAndNotifyAsync(store, ctx, key, storedKey, value);
    }

    /// <summary>The first change to a global: it is stored at its 0, then changed like any value.</summary>
    private async Task<bool> SetDefaultHeldAsync(
        KeyValueStore store,
        IWiredExecutionContext ctx,
        WiredVariableKey key,
        WiredVariableKey storedKey,
        WiredVariableValue value
    )
    {
        if (!await store.GiveValueAsync(storedKey, new WiredVariableValue(0), false))
            return false;

        return await SetAndNotifyAsync(store, ctx, key, storedKey, value);
    }

    public bool TryGetTimestamps(
        in WiredVariableKey key,
        out long createdAtMs,
        out long updatedAtMs
    )
    {
        createdAtMs = 0;
        updatedAtMs = 0;

        return TryGetStore(key, out var store, out var storedKey)
            && store is not null
            && store.TryGetTimestamps(storedKey, out createdAtMs, out updatedAtMs);
    }

    /// <summary>
    /// Every player a permanent user variable holds a value for, present in the room or not, by
    /// player id, with when the value was created and last changed (epoch ms). Nothing for a
    /// variable that only lives while its holders are in the room.
    /// </summary>
    public IEnumerable<(
        int PlayerId,
        WiredVariableValue Value,
        long CreatedAtMs,
        long UpdatedAtMs
    )> GetStoredUserValues()
    {
        if (_storage is null)
            yield break;

        foreach (var (storedKey, value) in _storage.Store)
        {
            if (
                storedKey.TargetType != WiredVariableTargetType.User
                || storedKey.VariableId != _variableId
            )
                continue;

            _storage.TryGetTimestamps(storedKey, out var createdAtMs, out var updatedAtMs);

            yield return (storedKey.TargetId, value, createdAtMs, updatedAtMs);
        }
    }

    /// <summary>
    /// The Web API names a player by id, in the room or not. One who is here is a holder like any
    /// other (by room index); one who is away only holds values in a permanent user variable,
    /// under their player id, which these read and write. No "variable changed" trigger hears
    /// these changes, as none hears <see cref="RemoveAllValues"/> for an absent player: the
    /// event names avatars by room index and they have none.
    /// </summary>
    public bool KeepsAbsentPlayers =>
        _storage is not null && GetVarSnapshot().TargetType == WiredVariableTargetType.User;

    public bool TryGetAbsentPlayerValue(
        int playerId,
        out WiredVariableValue value,
        out long createdAtMs,
        out long updatedAtMs
    )
    {
        value = WiredVariableValue.Default;
        createdAtMs = 0;
        updatedAtMs = 0;

        var storedKey = AbsentPlayerKey(playerId);

        return KeepsAbsentPlayers
            && _storage!.TryGetValue(storedKey, out value)
            && _storage.TryGetTimestamps(storedKey, out createdAtMs, out updatedAtMs);
    }

    /// <summary>Gives (<paramref name="create"/>, replacing a value) or changes an absent player's value.</summary>
    public async Task<bool> WriteAbsentPlayerValueAsync(
        int playerId,
        WiredVariableValue value,
        bool create,
        IWiredExecutionContext ctx
    )
    {
        if (!KeepsAbsentPlayers)
            return false;

        var storedKey = AbsentPlayerKey(playerId);
        var existed = _storage!.TryGetValue(storedKey, out var previous);

        if (create)
        {
            if (
                !existed
                && RefusesAsFull(box => box.TryGetAbsentPlayerValue(playerId, out _, out _, out _))
            )
                return false;

            value = Given(value);

            if (!await _storage.GiveValueAsync(storedKey, value, replace: true))
                return false;

            ShareChange(
                storedKey,
                WiredVariableChangeType.Created,
                value,
                existed ? previous : value,
                replace: true
            );

            return true;
        }

        if (!existed || !await _storage.SetValueAsync(ctx, storedKey, value))
            return false;

        ShareChange(storedKey, WiredVariableChangeType.Updated, value, previous);

        return true;
    }

    public bool RemoveAbsentPlayerValue(int playerId)
    {
        var storedKey = AbsentPlayerKey(playerId);

        if (
            !KeepsAbsentPlayers
            || !_storage!.TryGetValue(storedKey, out var previous)
            || !_storage.RemoveValue(storedKey)
        )
            return false;

        ShareChange(storedKey, WiredVariableChangeType.Removed, previous, previous);

        return true;
    }

    private WiredVariableKey AbsentPlayerKey(int playerId) =>
        new(_variableId, WiredVariableTargetType.User, playerId);

    public virtual bool RemoveValue(WiredVariableKey key)
    {
        if (!TryGetStore(key, out var store, out var storedKey) || store is null)
            return false;

        if (!store.TryGetValue(storedKey, out var previous) || !store.RemoveValue(storedKey))
            return false;

        PublishChange(key, WiredVariableChangeType.Removed, previous, previous);
        ShareChange(storedKey, WiredVariableChangeType.Removed, previous, previous);

        return true;
    }

    /// <summary>
    /// Takes the variable from every holder the box itself keeps, present in the room or not.
    /// A holder in the room is told like any other removal; an absent player is not, as the
    /// change event names avatars by room index and they have none. A variable that lives in
    /// the shared room-active stores keeps no list of its own, so there is nothing to walk: zero.
    /// </summary>
    public int RemoveAllValues()
    {
        if (_storage is null)
            return 0;

        var removed = 0;

        // Copied first: each removal changes the store being walked.
        WiredVariableKey[] storedKeys = [.. _storage.Store.Keys];

        foreach (var storedKey in storedKeys)
        {
            if (
                !CanBind(storedKey)
                || !_storage.TryGetValue(storedKey, out var previous)
                || !_storage.RemoveValue(storedKey)
            )
                continue;

            removed++;

            if (TryGetLiveKey(storedKey, out var key))
                PublishChange(key, WiredVariableChangeType.Removed, previous, previous);

            ShareChange(storedKey, WiredVariableChangeType.Removed, previous, previous);
        }

        return removed;
    }

    /// <summary>
    /// What a holder given this variable holds: the number it was given, or -1 for a variable
    /// made without a value, as a flag holds (<see cref="WiredVariableValue.NoNumber"/>). On
    /// Habbo a user variable saved without "Has value" reads -1 once Give Variable has given it
    /// 1 or 0 (official lab replay wlab6/1, wlab6/4).
    /// </summary>
    protected WiredVariableValue Given(WiredVariableValue value) =>
        GetVarSnapshot().Flags.Has(WiredVariableFlags.HasValue)
            ? value
            : WiredVariableValue.NoNumber;

    private async Task<bool> GiveAndNotifyAsync(
        KeyValueStore store,
        WiredVariableKey key,
        WiredVariableKey storedKey,
        WiredVariableValue value,
        bool replace
    )
    {
        value = Given(value);

        var existed = store.TryGetValue(storedKey, out var previous);

        if (!await store.GiveValueAsync(storedKey, value, replace))
            return false;

        // A give is a creation even when it overrides a value the holder already had: the
        // "created" trigger fires for the replacement too, where a Change Variable on it does
        // not (official client capture: give with override twice, change once).
        PublishChange(key, WiredVariableChangeType.Created, value, existed ? previous : value);
        ShareChange(
            storedKey,
            WiredVariableChangeType.Created,
            value,
            existed ? previous : value,
            replace: true
        );

        return true;
    }

    private async Task<bool> SetAndNotifyAsync(
        KeyValueStore store,
        IWiredExecutionContext ctx,
        WiredVariableKey key,
        WiredVariableKey storedKey,
        WiredVariableValue value
    )
    {
        store.TryGetValue(storedKey, out var previous);

        if (!await store.SetValueAsync(ctx, storedKey, value))
            return false;

        PublishChange(key, WiredVariableChangeType.Updated, value, previous);
        ShareChange(storedKey, WiredVariableChangeType.Updated, value, previous);

        return true;
    }

    /// <summary>Feeds the "variable changed" trigger. Fire-and-forget: the event is queued.</summary>
    protected void PublishChange(
        WiredVariableKey key,
        WiredVariableChangeType changeType,
        WiredVariableValue value,
        WiredVariableValue previous,
        WiredVariableChangeOriginType? origin = null
    )
    {
        // A value going up flashes the box between 2 and 3, going down between 4 and 5 (recorded on
        // hhus, WIN63-202610121709: a room variable counted down 5,4,5,4 then up 2,3,2,3).
        // A give flashes it to 6 (official client capture 2026-10-24T15-54-49 user variable and
        // 22-59-11 furni variable, 1/1 each, the +1 changes after it 2,3,2); 7 for the next give
        // follows the pairs above (inference). A removal flashes it to 8 (official client capture
        // 2026-10-25T01-22-35, furni and user variable, 1/1 each); 9 next is inferred the same way.
        if (changeType == WiredVariableChangeType.Updated && value.Value != previous.Value)
        {
            var resting = value.Value > previous.Value ? 2 : 4;

            Flash(resting, resting + 1);
        }
        else if (changeType == WiredVariableChangeType.Created)
        {
            Flash(6, 7);
        }
        else if (changeType == WiredVariableChangeType.Removed)
        {
            Flash(8, 9);
        }

        _ctx.PublishRoomEventAsync(
                new WiredVariableChangedEvent
                {
                    RoomId = _ctx.RoomId,
                    CausedBy = ActionContext.CreateForWired(_ctx.RoomId),
                    VariableId = key.VariableId,
                    TargetType = key.TargetType,
                    TargetId = key.TargetId,
                    ChangeType = changeType,
                    Value = value,
                    PreviousValue = previous,
                    Origin = origin ?? WiredSystem.ChangeOrigin,
                    BoxId = _ctx.ObjectId.Value,
                },
                System.Threading.CancellationToken.None
            )
            .LogAndForget(Logger, "publish an event in room {RoomId}", _roomGrain.RoomId);
    }

    /// <summary>
    /// A "Permanent, shared" user or global variable: other rooms of its owner may use it through
    /// "WIRED Variable: From Another Room" (Wired Faculty, variables-info #5). Its values stay
    /// here, in the box; the rooms using it hold a copy that every change is sent to.
    /// </summary>
    public bool IsShared =>
        _storage is not null
        && GetVarSnapshot().AvailabilityType == WiredAvailabilityType.Shared
        && TargetType is WiredVariableTargetType.User or WiredVariableTargetType.Global;

    private const string SHARED_REFERRERS_SECTION = "shared_referrers";

    /// <summary>The rooms using this shared variable, kept with the box so a reload still knows them.</summary>
    private HashSet<int>? _referrers;

    private HashSet<int> Referrers =>
        _referrers ??= FurnitureExtraDataSections.Read<HashSet<int>>(
            _ctx.RoomObject.ExtraData,
            SHARED_REFERRERS_SECTION,
            Logger
        ) ?? [];

    /// <summary>
    /// Every value of this shared variable, by holder (player id, or 0 for a global), and
    /// <paramref name="referrer"/> is told of every change from now on. Null when it is not shared.
    /// </summary>
    public SharedWiredVariableStateSnapshot? SubscribeShared(RoomId referrer)
    {
        if (!IsShared || _storage is null)
            return null;

        if (referrer != _ctx.RoomId && Referrers.Add(referrer.Value))
            _ctx.RoomObject.ExtraData.UpdateSection(
                SHARED_REFERRERS_SECTION,
                JsonSerializer.SerializeToNode(Referrers)
            );

        var values = ImmutableDictionary.CreateBuilder<int, long>();

        foreach (var (storedKey, value) in _storage.Store)
        {
            if (CanBind(storedKey))
                values[storedKey.TargetId] = value.Value;
        }

        return new SharedWiredVariableStateSnapshot
        {
            Variable = GetVarSnapshot(),
            Values = values.ToImmutable(),
            Addons = GetSharedAddons(),
        };
    }

    /// <summary>The rooms using this shared variable.</summary>
    public IReadOnlyCollection<int> SharedReferrers => Referrers;

    /// <summary>The share add-on on this variable's stack, if any.</summary>
    public Addons.WiredAddonVariableShare? GetShareAddon() =>
        FurniModule
            .GetFloorItemsOnTile(_ctx.GetTileIdx())
            .Select(item => item.Logic)
            .OfType<Addons.WiredAddonVariableShare>()
            .FirstOrDefault();

    /// <summary>
    /// What a share add-on on this variable's stack passes on to the rooms using it ("Place a Share
    /// Add-on on top of a permanently shared Variable", Wired Faculty 19/10/2026): what it took at
    /// its last Synchronize. Null without one, or before its first Synchronize: Habbo's importing
    /// room showed a shared text connector only after one, and the one taken then until the next,
    /// edits and Share ticks in between notwithstanding (official client capture lab61 (c),
    /// WIN63-202610201032).
    /// </summary>
    public SharedWiredVariableAddonsSnapshot? GetSharedAddons() => GetShareAddon()?.Synchronized;

    /// <summary>
    /// The add-ons of the categories <paramref name="share"/> ticks, as they stand on this
    /// variable's stack now: what a Synchronize takes. Text connectors are passed as this
    /// variable shows them.
    /// </summary>
    public SharedWiredVariableAddonsSnapshot BuildSharedAddons(Addons.WiredAddonVariableShare share)
    {
        var categories = share.Categories;
        var addons = GetSharedTileAddons(categories);

        if (!categories.HasFlag(WiredVariableAddonCategories.TextConnectors))
            return new SharedWiredVariableAddonsSnapshot
            {
                Categories = categories,
                Addons = addons,
            };

        return new SharedWiredVariableAddonsSnapshot
        {
            Categories = categories,
            HasTextConnector = HasTextConnector(),
            TextConnectors = GetTextConnectors(),
            TextConnectorFallback = GetTextConnectorFallback(),
            Addons = addons,
        };
    }

    /// <summary>
    /// The subvariable creators and variable fx on this variable's stack, of the ticked
    /// categories, as saved there. A Synchronize loads them first (<see cref="LoadTileAddonsAsync"/>).
    /// </summary>
    private ImmutableArray<SharedWiredVariableAddonSnapshot> GetSharedTileAddons(
        WiredVariableAddonCategories categories
    )
    {
        var addons = ImmutableArray.CreateBuilder<SharedWiredVariableAddonSnapshot>();

        foreach (var item in FurniModule.GetFloorItemsOnTile(_ctx.GetTileIdx()))
        {
            var category = item.Logic switch
            {
                Addons.FurnitureWiredSubVariableAddonLogic =>
                    WiredVariableAddonCategories.SubVariableCreators,
                Addons.VariableFx.FurnitureWiredVariableFxLogic =>
                    WiredVariableAddonCategories.VariableFx,
                _ => WiredVariableAddonCategories.None,
            };

            if (
                category != WiredVariableAddonCategories.None
                && categories.HasFlag(category)
                && item.Logic is FurnitureWiredLogic addon
                && addon.ToSharedAddon(category) is { } shared
            )
                addons.Add(shared);
        }

        return addons.ToImmutable();
    }

    /// <summary>Loads the add-ons on this variable's stack that the wired system has not reached yet.</summary>
    public async Task LoadTileAddonsAsync(CancellationToken ct)
    {
        foreach (var item in FurniModule.GetFloorItemsOnTile(_ctx.GetTileIdx()).ToList())
        {
            if (item.Logic is Addons.FurnitureWiredAddonLogic addon)
                await addon.EnsureWiredLoadedAsync(ct);
        }
    }

    /// <summary>
    /// Applies a change another room's wired made, as if this room's wired had: the value is kept
    /// here, this room's "variable changed" triggers hear of it as coming from another room, and
    /// every other room using the variable is told. The flags hold as they do here: a variable
    /// without a value takes no updates, and a global can be neither given nor taken.
    /// </summary>
    public async Task<bool> ApplySharedChangeAsync(SharedWiredVariableChange change, RoomId origin)
    {
        if (!IsShared || _storage is null)
            return false;

        var flags = GetVarSnapshot().Flags;
        var storedKey = new WiredVariableKey(_variableId, TargetType, change.HolderId);
        var existed = _storage.TryGetValue(storedKey, out var previous);
        var changed = Given(new WiredVariableValue(change.Value));
        bool applied;

        switch (change.ChangeType)
        {
            case WiredVariableChangeType.Created:
                applied =
                    flags.Has(WiredVariableFlags.CanCreateAndDelete)
                    && await _storage.GiveValueAsync(storedKey, changed, change.Replace);
                break;
            case WiredVariableChangeType.Updated:
                if (!flags.Has(WiredVariableFlags.CanWriteValue))
                    return false;

                // A global holds its 0 before anything is stored for it.
                if (!existed && TargetType == WiredVariableTargetType.Global)
                    await _storage.GiveValueAsync(storedKey, new WiredVariableValue(0), false);

                applied = await _storage.SetValueAsync(null!, storedKey, changed);
                break;
            case WiredVariableChangeType.Removed:
                applied =
                    flags.Has(WiredVariableFlags.CanCreateAndDelete)
                    && _storage.RemoveValue(storedKey);
                break;
            default:
                return false;
        }

        if (!applied)
            return false;

        var value = change.ChangeType == WiredVariableChangeType.Removed ? previous : changed;
        var before = existed ? previous : value;

        if (TryGetLiveKey(storedKey, out var key))
            PublishChange(
                key,
                change.ChangeType == WiredVariableChangeType.Created && existed
                    ? WiredVariableChangeType.Updated
                    : change.ChangeType,
                value,
                before,
                WiredVariableChangeOriginType.AnotherRoom
            );

        ShareChange(storedKey, change.ChangeType, value, before, change.Replace, origin);

        return true;
    }

    /// <summary>Tells the rooms using this shared variable (those loaded now) of a change.</summary>
    private void ShareChange(
        WiredVariableKey storedKey,
        WiredVariableChangeType changeType,
        WiredVariableValue value,
        WiredVariableValue previous,
        bool replace = false,
        RoomId? except = null
    )
    {
        if (!IsShared || Referrers.Count == 0)
            return;

        WiredSharedVariableSystem.ShareVariableChange(
            _variableId,
            new SharedWiredVariableChange
            {
                ChangeType = changeType,
                HolderId = storedKey.TargetId,
                Value = value.Value,
                Previous = previous.Value,
                Replace = replace,
            },
            [.. Referrers],
            except
        );
    }

    /// <summary>
    /// The text a text connector addon on the same tile shows for a value it has no label for
    /// (its <c>_=</c> line), or null.
    /// </summary>
    public virtual string? GetTextConnectorFallback() =>
        TextConnectorsOnTile()
            .Select(connector => connector.GetFallback())
            .FirstOrDefault(fallback => fallback is not null);

    /// <summary>
    /// Whether a text connector addon applies to the variable: one stands on its tile. Habbo
    /// flags the variable as text connected for an empty addon too (official client capture,
    /// WIN63-202610121709: "hp" with an empty Text Connector on its stack, hasTextConnector with
    /// 0 entries).
    /// </summary>
    public virtual bool HasTextConnector() =>
        FurniModule
            .GetFloorItemsOnTile(_ctx.GetTileIdx())
            .Any(item => item.Logic is Addons.WiredAddonVariableTextConnector);

    /// <summary>The value a text connector on the same tile gives empty text ("0="), if any.</summary>
    public WiredVariableValue? GetEmptyTextValue() =>
        TextConnectorsOnTile()
            .Select(connector => connector.GetEmptyTextValue())
            .FirstOrDefault(value => value is not null);

    /// <summary>
    /// The labels the text connector addons on the same tile give the values. Several merge, and
    /// on a value two of them label the one with the lower item id wins, wherever it stands in
    /// the stack and whichever was saved last (official client capture 2026-10-24, wired matrix
    /// addon.1000.R2, 7/7).
    /// </summary>
    public virtual Dictionary<WiredVariableValue, string> GetTextConnectors()
    {
        var connectors = new Dictionary<WiredVariableValue, string>();

        foreach (var connector in TextConnectorsOnTile())
        {
            foreach (var (value, label) in connector.GetConnectors())
                connectors.TryAdd(value, label);
        }

        return connectors;
    }

    /// <summary>The text connector addons on the same tile, lowest item id first.</summary>
    private IEnumerable<Addons.WiredAddonVariableTextConnector> TextConnectorsOnTile() =>
        FurniModule
            .GetFloorItemsOnTile(_ctx.GetTileIdx())
            .Select(item => item.Logic)
            .OfType<Addons.WiredAddonVariableTextConnector>()
            .OrderBy(connector => connector.ObjectId.Value);

    protected override async Task FillInternalDataAsync(CancellationToken ct)
    {
        _varSnapshot = null;

        await base.FillInternalDataAsync(ct);

        var snapshot = GetVarSnapshot();

        if (KeepsOwnValues && snapshot.AvailabilityType.IsPermanent())
        {
            if (_storage == null)
            {
                if (
                    _ctx.RoomObject.ExtraData.TryGetSection(
                        ExtraDataSectionType.STORAGE,
                        out var storageElement
                    )
                )
                {
                    _storage = storageElement.Deserialize<KeyValueStore>();
                }
                else
                {
                    _storage = new();
                }

                if (_storage is not null)
                    _storage.Clock = _roomGrain._time;

                _storage?.SetAction(() => WiredSystem.StorageChanged(this));
            }
        }
    }

    /// <summary>
    /// Where the value for a key lives, and the key it is kept under there. A permanent user
    /// variable keeps a player's value under their player id: the room index every user
    /// variable is otherwise keyed by is handed out afresh each time they enter, so a value kept
    /// under it was lost when they left and found by whoever got that index next. A pet or bot
    /// has no id of its own that cannot collide with a player's, so its values stay in the
    /// room-active store and last as long as it is in the room. A user who is not in the room has
    /// no store here: a delayed Give Variable reaching a user who left before it ran is lost,
    /// a permanent value keeps what it held and one held while in the room is not given (official
    /// client capture 2026-10-24, WIN63-202610201032, action.39.B2 2/2). The one exception is
    /// the user whose leaving is running its stacks: those read and change what it held
    /// (<c>RoomWiredSystem.TryGetAvatarOrLeaver</c>). A room-active holder that was never given
    /// anything has no store until a give asks to <paramref name="create"/> one; until then it
    /// holds nothing, which is what an empty store answered.
    /// </summary>
    private bool TryGetStore(
        WiredVariableKey key,
        out KeyValueStore? store,
        out WiredVariableKey storedKey,
        bool create = false
    )
    {
        storedKey = key;

        if (_storage is not null && key.TargetType != WiredVariableTargetType.User)
        {
            store = _storage;

            return true;
        }

        store = null;
        IRoomAvatar? avatar = null;

        if (
            key.TargetType == WiredVariableTargetType.User
            && !WiredSystem.TryGetAvatarOrLeaver(RoomObjectId.Parse(key.TargetId), out avatar)
        )
            return false;

        if (_storage is not null && avatar is IRoomPlayer player)
        {
            storedKey = key with { TargetId = player.PlayerId.Value };
            store = _storage;

            return true;
        }

        return WiredSystem.TryGetStoreForKey(key, create, out store);
    }

    /// <summary>
    /// The key a stored value is known by in the room right now: a player's id turned back into
    /// their room index, or false when they are not here.
    /// </summary>
    protected bool TryGetLiveKey(WiredVariableKey storedKey, out WiredVariableKey key)
    {
        key = storedKey;

        if (storedKey.TargetType != WiredVariableTargetType.User)
            return true;

        if (!AvatarModule.TryGetPlayer(new PlayerId(storedKey.TargetId), out var player))
            return false;

        key = storedKey with { TargetId = player.ObjectId.Value };

        return true;
    }

    public WiredVariableSnapshot GetVarSnapshot() => _varSnapshot ??= BuildVarSnapshot();

    protected virtual WiredVariableSnapshot BuildVarSnapshot()
    {
        var textConnectors = GetTextConnectors();
        var fallback = GetTextConnectorFallback();
        var flags =
            HasTextConnector() || textConnectors.Count > 0 || fallback is not null
                ? Flags | WiredVariableFlags.HasTextConnector
                : Flags;
        var variableHash = WiredVariableHashBuilder.HashValues(
            _wiredData.StringParam,
            AvailabilityType,
            TargetType,
            flags,
            textConnectors,
            fallback
        );

        return new()
        {
            VariableId = _variableId,
            VariableName = _wiredData.StringParam,
            VariableType = WiredVariableType.Created,
            VariableHash = variableHash,
            AvailabilityType = AvailabilityType,
            TargetType = TargetType,
            Flags = flags,
            TextConnectors = textConnectors,
            TextConnectorFallback = fallback,
        };
    }

    /// <summary>
    /// Picking a variable up deletes what it stored and leaves every box that names it pointing
    /// at nothing, so the player is asked first (<c>wiredfurni.variables.pickup.body</c>).
    /// </summary>
    public override FurniturePickupConfirmation? GetPickupConfirmation() =>
        FurniturePickupConfirmation.WiredVariable;

    /// <summary>
    /// Writes what the box keeps into its extra data, the whole store as one section. Asked for
    /// by the wired system once per execution (<c>RoomWiredSystem.StorageChanged</c>), not by
    /// each write.
    /// </summary>
    internal void WriteStorage()
    {
        if (_storage is not null)
            _ctx.RoomObject.ExtraData.UpdateSection(
                ExtraDataSectionType.STORAGE,
                JsonSerializer.SerializeToNode(_storage, _storage.GetType())
            );
    }

    public override async Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        // Nothing is left to write: a store still waiting for the execution to end would be
        // written back into the furni on its way to the inventory.
        WiredSystem.DiscardUnsavedStorage(this);
        _ctx.RoomObject.ExtraData.DeleteSection(ExtraDataSectionType.STORAGE);

        // And what it keeps in the room's own stores while the room is active.
        if (_wiredData is not null)
            WiredSystem.ForgetVariableValues(GetVarSnapshot().VariableId);

        await base.OnPickupAsync(ctx, ct);
    }

    protected override Task OnWiredStackChangedAsync(
        ActionContext ctx,
        List<int> ids,
        CancellationToken ct
    ) =>
        _ctx.PublishRoomEventAsync(
            new WiredVariableBoxChangedEvent
            {
                RoomId = _ctx.RoomId,
                CausedBy = ctx,
                BoxIds = [_ctx.ObjectId.Value],
            },
            ct
        );
}

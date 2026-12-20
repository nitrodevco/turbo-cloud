using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Grains;
using Turbo.Rooms.Wired.Storage;

namespace Turbo.Rooms.Wired;

public abstract class WiredContext(RoomGrain roomGrain)
    : RoomGrainComponent(roomGrain),
        IWiredContext
{
    public IRoomGrain Room => _roomGrain;

    public IWiredPolicy Policy { get; init; } = new WiredPolicy();
    public IWiredSelectionSet Selected { get; init; } = new WiredSelectionSet();
    public IWiredSelectionSet SelectorPool { get; init; } = new WiredSelectionSet();
    public IWiredSelectionSet Signal { get; init; } = new WiredSelectionSet();
    public IWiredSelectionSet EventTargets { get; init; } = new WiredSelectionSet();

    /// <summary>
    /// The placeholders the stacks that signalled or called this one had, as their texts read
    /// when the signal went out: "placeholders stay active for the entire signal chain (unless
    /// they are overwritten)" (sirjonasxx, variables-info #20). This stack's own come first.
    /// </summary>
    public Dictionary<string, string> CarriedPlaceholders { get; init; } = [];
    public int Depth { get; init; }
    public Dictionary<string, int> Variables { get; init; } = [];

    /// <summary>
    /// The values of the room's context variables in this wired execution: one firing, the actions it
    /// schedules, and the stacks it signals or calls, which start from a copy.
    /// </summary>
    public KeyValueStore ContextValues { get; init; } = new();
    public CancellationToken CancellationToken { get; init; }

    public bool TryGetContextVariable(string key, out int value)
    {
        if (Variables.TryGetValue(key, out var intValue))
        {
            value = intValue;

            return true;
        }

        value = default;

        return false;
    }

    public Task<bool> SetContextVariableAsync(string key, int value)
    {
        Variables[key] = value;

        return Task.FromResult(true);
    }

    // A box's selection already resolved in this context, kept for that box's next read of it.
    private IWiredBox? _keptFor;
    private IWiredSelectionSet? _kept;

    /// <summary>
    /// <see cref="GetSelection"/> for a caller that only counts it before the box runs (what an
    /// action costs): the box's next <see cref="GetSelection"/> in this context is handed this
    /// same set rather than resolving every slot again, the whole room's furni included for a box
    /// reading them all. The set is then the box's alone, as every selection is.
    /// </summary>
    internal IWiredSelectionSet GetSelectionAndKeep(IWiredBox wired)
    {
        var selection = GetSelection(wired);

        _keptFor = wired;
        _kept = selection;

        return selection;
    }

    /// <summary>
    /// Resolves every input slot of a box against this firing: the triggering furni and users,
    /// the box's own picks, the selector pool, the forwarded signal payload or the whole room.
    /// </summary>
    public IWiredSelectionSet GetSelection(IWiredBox wired)
    {
        if (_kept is { } kept && ReferenceEquals(_keptFor, wired))
        {
            _keptFor = null;
            _kept = null;

            return kept;
        }

        var set = new WiredSelectionSet();

        foreach (var source in wired.GetFurniSources())
        {
            foreach (var sourceType in source)
            {
                switch (sourceType)
                {
                    case WiredFurniSourceType.TriggeredItem:
                        set.SelectedFurniIds.UnionWith(Selected.SelectedFurniIds);
                        break;
                    case WiredFurniSourceType.SelectedItems:
                    case WiredFurniSourceType.SnapshotItems:
                        AddExistingItems(set, wired.GetStuffIds());
                        AddExistingItems(set, wired.GetStuffIds2());
                        break;
                    case WiredFurniSourceType.SecondaryItems:
                        AddExistingItems(set, wired.GetStuffIds2());
                        break;
                    case WiredFurniSourceType.SelectorItems:
                        set.SelectedFurniIds.UnionWith(SelectorPool.SelectedFurniIds);
                        break;
                    case WiredFurniSourceType.SignalItems:
                        set.SelectedFurniIds.UnionWith(Signal.SelectedFurniIds);
                        break;
                    case WiredFurniSourceType.AllRoomItems:
                        foreach (var item in FurniModule.Items)
                            set.SelectedFurniIds.Add(item.ObjectId);
                        break;
                }
            }
        }

        foreach (var source in wired.GetPlayerSources())
        {
            foreach (var sourceType in source)
            {
                switch (sourceType)
                {
                    case WiredPlayerSourceType.TriggeredUser:
                    case WiredPlayerSourceType.ReachedUser:
                        set.SelectedAvatarIds.UnionWith(Selected.SelectedAvatarIds);
                        break;
                    case WiredPlayerSourceType.ClickedUser:
                        set.SelectedAvatarIds.UnionWith(EventTargets.SelectedAvatarIds);
                        break;
                    case WiredPlayerSourceType.SelectorUsers:
                        set.SelectedAvatarIds.UnionWith(SelectorPool.SelectedAvatarIds);
                        break;
                    case WiredPlayerSourceType.SignalUsers:
                        set.SelectedAvatarIds.UnionWith(Signal.SelectedAvatarIds);
                        break;
                    case WiredPlayerSourceType.UserByName:
                        AddPlayersByName(set, wired.GetSnapshot().StringParam);
                        break;
                    case WiredPlayerSourceType.AllRoomUsers:
                        foreach (var avatar in AvatarModule.Avatars)
                            set.SelectedAvatarIds.Add(avatar.ObjectId);
                        break;
                    case WiredPlayerSourceType.BotByName:
                    case WiredPlayerSourceType.PetByName:
                        // Neither is a player; the boxes resolve the bot or pet named themselves.
                        break;
                }
            }
        }

        return set;
    }

    public virtual WiredContextSnapshot GetSnapshot() =>
        new()
        {
            Variables = new Dictionary<string, int>(Variables),
            Selected = Selected.GetSnapshot(),
        };

    private void AddExistingItems(WiredSelectionSet set, List<int>? stuffIds)
    {
        if (stuffIds is null)
            return;

        foreach (var id in stuffIds)
        {
            if (FurniModule.HasItemAnywhere(id))
                set.SelectedFurniIds.Add(id);
        }
    }

    private void AddPlayersByName(WiredSelectionSet set, string names)
    {
        var wanted = WiredNameList.Parse(names);

        if (wanted.Count == 0)
            return;

        foreach (var avatar in AvatarModule.Avatars)
        {
            if (wanted.Contains(avatar.Name))
                set.SelectedAvatarIds.Add(avatar.ObjectId);
        }
    }
}

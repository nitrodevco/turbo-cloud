using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Rooms.Copies;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Primitives.Rooms.Wired.WebApi;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Addons;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Selectors;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Variables;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Storage;

namespace Turbo.Rooms.Copies;

/// <summary>
/// The extra data of a copy's furni once they have ids here. A copy names furni by the other
/// hotel's ids, in a teleporter's partner, a wired box's picks and snapshot, and the variables a
/// box makes; each is given the new furni's, and what names a furni the copy does not hold is
/// dropped and noted. A box is stored as its editor was sent it: the room holds it to the box's
/// own rules when it loads, as it does any stored box.
/// </summary>
internal sealed class RoomCopyWiring
{
    internal const char SUB_VARIABLE_SEPARATOR = '.';
    internal const string VARIABLE_BOX_PREFIX = "wf_var_";

    private const string NO_VARIABLE = "0";

    /// <summary>"id,state,rotation,x,y,altitude", as a remembered furni is written in a box's text.</summary>
    private const int SNAPSHOT_FIELD_COUNT = 6;

    /// <summary>A wall furni's offset along the wall, after the six: Habbo writes no wall furni there, a Turbo export does.</summary>
    private const int SNAPSHOT_WALL_OFFSET_FIELD = 6;

    /// <summary>
    /// The boxes that remember furni as they stood (<c>KeepsFurniSnapshot</c>): their text is that
    /// snapshot and not something a player typed. <c>RoomCopyWiringTests</c> holds this to the classes.
    /// </summary>
    internal static readonly FrozenSet<string> SNAPSHOT_BOXES = FrozenSet.Create(
        StringComparer.Ordinal,
        WiredActionMatchToSnapshot.LOGIC_NAME,
        WiredActionPlaceFurni.LOGIC_NAME,
        WiredConditionItemMatches.LOGIC_NAME,
        WiredNegativeConditionItemMatches.LOGIC_NAME,
        WiredTriggerItemStateUpdated.LOGIC_NAME
    );

    /// <summary>Those of <see cref="SNAPSHOT_BOXES"/> that remember floor furni only.</summary>
    internal static readonly FrozenSet<string> FLOOR_SNAPSHOT_BOXES = FrozenSet.Create(
        StringComparer.Ordinal,
        WiredActionPlaceFurni.LOGIC_NAME
    );

    /// <summary>The boxes that may name a group by its id, which is another group's here.</summary>
    private static readonly FrozenSet<string> GROUP_BOXES = FrozenSet.Create(
        StringComparer.Ordinal,
        WiredConditionGroupMember.LOGIC_NAME,
        WiredNegativeConditionGroupMember.LOGIC_NAME,
        WiredSelectorEntitiesInGroup.LOGIC_NAME
    );

    /// <summary>The boxes only staff may save (<c>MinimumControllerLevelToSave</c>): they give out badges, furni, achievements and reward track prizes.</summary>
    internal static readonly FrozenSet<string> STAFF_BOXES = FrozenSet.Create(
        StringComparer.Ordinal,
        WiredActionGiveReward.LOGIC_NAME,
        WiredActionProgressRewardTrack.LOGIC_NAME,
        WiredActionResetRewardTrack.LOGIC_NAME,
        WiredAddonAchievementEnabler.LOGIC_NAME
    );

    private readonly RoomCopyDraft _draft;
    private readonly RoomCopyContracts _contracts;
    private readonly long _nowMs;
    private readonly Dictionary<long, int> _furniByCopyId = [];
    private readonly Dictionary<string, VariableBox> _boxByVariable = new(StringComparer.Ordinal);
    private readonly Dictionary<int, List<RoomCopyVariable>> _keptVariablesByBox = [];

    /// <summary>The box that makes a variable, by its place in the draft, and which of the variables an add-on derives it is.</summary>
    private readonly record struct VariableBox(int Furni, int? SubIndex);

    public RoomCopyWiring(RoomCopyDraft draft, RoomCopyContracts contracts, DateTimeOffset now)
    {
        _draft = draft;
        _contracts = contracts;
        _nowMs = now.ToUnixTimeMilliseconds();

        for (var i = 0; i < draft.Furni.Count; i++)
            _furniByCopyId.TryAdd(draft.Furni[i].CopyId, i);

        FindVariableBoxes();
    }

    /// <summary>Each furni's extra data, given the ids they were made with; both in the draft's order.</summary>
    public IReadOnlyList<string?> ExtraDataOf(IReadOnlyList<int> ids, RoomCopyNotes notes)
    {
        var result = new string?[_draft.Furni.Count];

        for (var i = 0; i < result.Length; i++)
        {
            var furni = _draft.Furni[i];
            var sections = (JsonObject)furni.Sections.DeepClone();

            if (furni.Floor is { } item)
            {
                Link(sections, furni, item, ids, notes);

                if (item.Wired is { } wired)
                    Wire(sections, furni, wired, ids, notes);

                if (item.Contract is { } contract)
                    Contract(sections, contract, ids[i], notes);

                if (_keptVariablesByBox.TryGetValue(i, out var variables))
                    Store(sections, variables, ids[i], ids, notes);

                if (furni.Definition.LogicName == FurnitureWiredLinkLogic.CLASSNAME)
                    notes.Add("WIRED Links are connected to no network yet");
            }

            result[i] = sections.Count == 0 ? null : sections.ToJsonString();
        }

        return result;
    }

    private void Link(
        JsonObject sections,
        RoomCopyDraftFurni furni,
        RoomCopyFloorItem item,
        IReadOnlyList<int> ids,
        RoomCopyNotes notes
    )
    {
        if (!TeleportFurniture.IsLinkedPair(furni.Definition.LogicName, furni.Definition.Name))
            return;

        if (_furniByCopyId.TryGetValue(item.Extra, out var partner))
            sections[RoomLinkerData.SECTION] = FurnitureExtraDataSections.ToNode(
                new RoomLinkerData { ItemId = ids[partner] }
            );
        else
            notes.Add(
                "Teleporters and room linkers whose other half is not in this room lead nowhere"
            );
    }

    private void Wire(
        JsonObject sections,
        RoomCopyDraftFurni box,
        RoomCopyWired wired,
        IReadOnlyList<int> ids,
        RoomCopyNotes notes
    )
    {
        if (!RoomCopyFurniState.IsWiredBox(box.Definition.LogicName))
        {
            notes.Add($"This hotel has no logic for the wired box {box.Definition.Name}");

            return;
        }

        if (STAFF_BOXES.Contains(box.Definition.LogicName))
        {
            notes.Add("Boxes that give rewards come unset: only staff may set them");

            return;
        }

        if (box.Definition.LogicName == WiredWebApiKeys.ADDON_LOGIC)
        {
            notes.Add("Web API add-ons come unset: their keys are made again in the room");

            return;
        }

        var picks = Picks(wired.Furni, notes);
        var text = wired.Text ?? string.Empty;

        if (SNAPSHOT_BOXES.Contains(box.Definition.LogicName))
        {
            Remember(sections, box.Definition.LogicName, picks, text, ids, notes);

            text = string.Empty;
        }
        else if (GROUP_BOXES.Contains(box.Definition.LogicName) && text.Length > 0)
        {
            notes.Add("Boxes that ask for one group ask for the room's own group here");

            text = string.Empty;
        }

        var variables = wired.Variables.Select(x => VariableId(x, ids, notes));

        if (box.Definition.LogicName == WiredVariableReference.LOGIC_NAME)
        {
            notes.Add("References to a variable of another room refer to none until they are set");

            variables = [];
        }
        else if (box.Definition.LogicName == WiredAddonVariableShare.LOGIC_NAME)
            notes.Add("Variables shared with other rooms are shared with none until those are set");

        sections[ExtraDataSectionType.WIRED] = JsonSerializer.SerializeToNode(
            new WiredData
            {
                IntParams = [.. wired.Ints],
                StringParam = text,
                StuffIds = [.. picks.Select(x => ids[x])],
                StuffIds2 = [.. Picks(wired.Furni2, notes).Select(x => ids[x])],
                VariableIds = [.. variables],
                FurniSources =
                [
                    .. wired.FurniSources.Select(x =>
                        new[] { WiredFurniSourceTypeExtensions.FromProtocolId((WiredSourceType)x) }
                    ),
                ],
                PlayerSources =
                [
                    .. wired.UserSources.Select(x =>
                        new[] { WiredPlayerSourceTypeExtensions.FromProtocolId((WiredSourceType)x) }
                    ),
                ],
                DefinitionSpecifics = Specifics(wired),
            }
        );
    }

    /// <summary>What a box of the kind stores besides its params (<c>GetDefinitionSpecificTypes</c>).</summary>
    private static List<object> Specifics(RoomCopyWired wired) =>
        wired.Kind switch
        {
            WiredType.Action => [wired.Delay ?? 0],
            WiredType.Condition => [wired.Quantifier ?? 0],
            WiredType.Selector => [wired.IsFilter ?? false, wired.IsInvert ?? false],
            _ => [],
        };

    private List<int> Picks(IReadOnlyList<long> picked, RoomCopyNotes notes)
    {
        List<int> picks = [];

        foreach (var id in picked)
        {
            if (_furniByCopyId.TryGetValue(id, out var furni))
                picks.Add(furni);
            else
                notes.Add("Wired boxes lose a picked furni that did not come along");
        }

        return picks;
    }

    /// <summary>
    /// A match box's remembered furni. From Habbo the text has the floor furni, with "N" for a part
    /// the box does not look at; what it leaves out is taken from the furni as it stands in the copy.
    /// </summary>
    private void Remember(
        JsonObject sections,
        string logic,
        List<int> picks,
        string text,
        IReadOnlyList<int> ids,
        RoomCopyNotes notes
    )
    {
        var told = text.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Split(','))
            .Where(x => x.Length >= SNAPSHOT_FIELD_COUNT && long.TryParse(x[0], out _))
            .GroupBy(x => long.Parse(x[0], CultureInfo.InvariantCulture))
            .ToDictionary(x => x.Key, x => x.First());
        Dictionary<int, WiredFurniSnapshotEntry> floor = [];
        Dictionary<int, WiredWallSnapshotEntry> wall = [];

        foreach (var pick in picks)
        {
            var furni = _draft.Furni[pick];
            var at = furni.Position;

            if (!told.TryGetValue(furni.CopyId, out var entry))
                notes.Add("Match boxes remember a furni as it stands when they were not told more");

            int Part(int index, int standing) =>
                int.TryParse(
                    entry?.ElementAtOrDefault(index),
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var value
                )
                    ? value
                    : standing;

            // A told wall place counts in the copy's wall scale, as the furni's own did (RoomCopyWallScale).
            int WallPart(int index, int standing) =>
                int.TryParse(
                    entry?.ElementAtOrDefault(index),
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var value
                )
                    ? _draft.WallScale.Offset(value)
                    : standing;

            if (furni.Floor is not null)
                floor[ids[pick]] = new(
                    Part(1, furni.State),
                    Part(2, (int)at.Rotation),
                    Part(3, at.X),
                    Part(4, at.Y),
                    Part(5, Altitude.FromValue(at.Z).ToInt()),
                    furni.Definition.Id
                );
            else if (!FLOOR_SNAPSHOT_BOXES.Contains(logic))
                wall[ids[pick]] = new(
                    Part(1, furni.State),
                    Part(3, at.X),
                    Part(4, at.Y),
                    WallPart(SNAPSHOT_WALL_OFFSET_FIELD, at.WallOffset ?? 0),
                    WallPart(5, (int)at.Z),
                    Part(2, (int)at.Rotation),
                    furni.Definition.Id
                );
        }

        if (floor.Count > 0)
            sections[WiredFurniSnapshotEntry.SECTION] = FurnitureExtraDataSections.ToNode(floor);

        if (wall.Count > 0)
            sections[WiredWallSnapshotEntry.SECTION] = FurnitureExtraDataSections.ToNode(wall);
    }

    private void Contract(
        JsonObject sections,
        RoomCopyContract contract,
        int itemId,
        RoomCopyNotes notes
    )
    {
        if (RoomCopyContracts.IsEmpty(contract))
            return;

        if (_contracts.Translate(contract, itemId) is { } kept)
            sections[WiredContractData.SECTION] = FurnitureExtraDataSections.ToNode(
                new WiredContractData { Contract = kept }
            );
        else
            notes.Add("Contracts this hotel cannot keep (a furni it does not have) come unset");
    }

    private string VariableId(string? id, IReadOnlyList<int> ids, RoomCopyNotes notes)
    {
        if (id is null || !WiredVariableId.TryParse(id, out var known) || known.Value == 0)
            return NO_VARIABLE;

        // A variable every room has goes by the client's own fixed id.
        if (id is ['-' or '~', ..])
            return known.ToString();

        if (_boxByVariable.TryGetValue(id, out var box))
            return IdOf(box, ids).ToString();

        notes.Add("Wired boxes lose a variable whose box did not come along");

        return NO_VARIABLE;
    }

    private static WiredVariableId IdOf(VariableBox box, IReadOnlyList<int> ids) =>
        box.SubIndex is { } index
            ? WiredVariableId.OfBox(ids[box.Furni], index)
            : WiredVariableId.OfBox(ids[box.Furni]);

    /// <summary>
    /// Which furni makes each variable. The copy has a variable's id and name, and a box its name
    /// only; a room takes a name once, so the name says which box it is. One an add-on derives is
    /// called <c>parent.part</c>, and the add-on stands on the parent's tile.
    /// </summary>
    private void FindVariableBoxes()
    {
        Dictionary<string, int> boxes = new(StringComparer.Ordinal);

        for (var i = 0; i < _draft.Furni.Count; i++)
        {
            var furni = _draft.Furni[i];

            if (
                furni.Definition.LogicName.StartsWith(VARIABLE_BOX_PREFIX, StringComparison.Ordinal)
                && furni.Floor?.Wired?.Text is { Length: > 0 } text
            )
                boxes.TryAdd(
                    WiredNameRules.NormalizeVariableName(text.Split(WiredTextField.SEPARATOR)[0]),
                    i
                );
        }

        foreach (var variable in _draft.Variables)
        {
            if (variable.Id is not { } id || variable.Name is not { } variableName)
                continue;

            var name = WiredNameRules.NormalizeVariableName(variableName);

            if (boxes.TryGetValue(name, out var box))
            {
                _boxByVariable[id] = new(box, null);

                if (
                    variable.Values.Count > 0
                    && ((WiredAvailabilityType)variable.Availability).IsPermanent()
                )
                    Kept(box).Add(variable);

                continue;
            }

            var split = name.LastIndexOf(SUB_VARIABLE_SEPARATOR);

            if (
                split > 0
                && boxes.TryGetValue(name[..split], out var parent)
                && DerivedBy(parent, name[(split + 1)..]) is { } derived
            )
                _boxByVariable[id] = derived;
        }

        List<RoomCopyVariable> Kept(int box)
        {
            if (!_keptVariablesByBox.TryGetValue(box, out var kept))
                _keptVariablesByBox[box] = kept = [];

            return kept;
        }
    }

    /// <summary>The variables an add-on of the logic derives from the one of the box it stands on, each at its index.</summary>
    internal static ImmutableArray<string> DerivedBy(string logic) =>
        logic switch
        {
            WiredAddonVariableLevelUp.LOGIC_NAME => WiredAddonVariableLevelUp.SUB_NAMES,
            WiredAddonVariableTimeUtil.LOGIC_NAME => WiredAddonVariableTimeUtil.SUB_NAMES,
            _ => [],
        };

    private VariableBox? DerivedBy(int parent, string part)
    {
        var tile = _draft.Furni[parent].Position;

        for (var i = 0; i < _draft.Furni.Count; i++)
        {
            var furni = _draft.Furni[i];

            if (furni.Position.X != tile.X || furni.Position.Y != tile.Y)
                continue;

            var index = DerivedBy(furni.Definition.LogicName).IndexOf(part);

            if (index >= 0)
                return new(i, index);
        }

        return null;
    }

    /// <summary>What a variable kept across unloads holds for the room and its furni, in the box that makes it.</summary>
    private void Store(
        JsonObject sections,
        List<RoomCopyVariable> variables,
        int boxId,
        IReadOnlyList<int> ids,
        RoomCopyNotes notes
    )
    {
        var store = new KeyValueStore();

        foreach (var variable in variables)
        {
            foreach (var held in variable.Values)
            {
                WiredVariableKey key;

                if (held.Furni is not { } copyId)
                    key = new(WiredVariableId.OfBox(boxId), WiredVariableTargetType.Global, 0);
                else if (_furniByCopyId.TryGetValue(copyId, out var furni))
                    key = new(
                        WiredVariableId.OfBox(boxId),
                        WiredVariableTargetType.Furni,
                        ids[furni]
                    );
                else
                {
                    notes.Add("Variables lose the value of a furni that did not come along");

                    continue;
                }

                store.Store[key] = held.Value;
                store.Timestamps[key] = new(_nowMs, _nowMs);
            }
        }

        if (store.Store.Count > 0)
            sections[ExtraDataSectionType.STORAGE] = JsonSerializer.SerializeToNode(store);
    }
}

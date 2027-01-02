using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Furniture.Wall;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;

public abstract partial class FurnitureWiredLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureFloorLogic(stuffDataFactory, ctx), IWiredBox
{
    public abstract WiredType WiredType { get; }
    public abstract int WiredCode { get; }

    protected override StuffPersistanceType _stuffPersistanceType =>
        StuffPersistanceType.RoomActive;

    protected IWiredData _wiredData = null!;

    /// <summary>
    /// The box's id; for a copy imported from another room (<see cref="ImportWiredAsync"/>), the
    /// id of the box it copies, so what it makes is known by the same ids in both rooms.
    /// </summary>
    public RoomObjectId ObjectId => _importedFrom ?? _ctx.ObjectId;

    /// <summary>
    /// The box in another room this one is a copy of: an add-on a "Variable Add-on: Import"
    /// takes over, run on the reference box it imports for. It is no furni of its own and never
    /// saves anything.
    /// </summary>
    private RoomObjectId? _importedFrom;

    public bool IsImported => _importedFrom is not null;

    private WiredDataSnapshot? _snapshot;

    public async Task LoadWiredAsync(CancellationToken ct)
    {
        await FillInternalDataAsync(ct);
    }

    /// <summary>
    /// Loads the box if the wired tick has not reached its stack yet (it was just placed, or the
    /// room has only just woken), so the editor can open or save it straight away.
    /// </summary>
    public Task EnsureWiredLoadedAsync(CancellationToken ct) =>
        _wiredData is null ? LoadWiredAsync(ct) : Task.CompletedTask;

    // Set while the box runs with a held configuration, which is not the box's to persist.
    private bool _runsHeldConfig;

    /// <summary>
    /// The box as it is saved now, for a run that has to keep it through a later save. A save
    /// stores new lists rather than changing the stored ones; the copy takes its own anyway.
    /// </summary>
    internal WiredHeldConfig CaptureConfig()
    {
        var held = new WiredData
        {
            IntParams = [.. _wiredData.IntParams],
            StringParam = _wiredData.StringParam,
            StuffIds = [.. _wiredData.StuffIds],
            StuffIds2 = [.. _wiredData.StuffIds2],
            VariableIds = [.. _wiredData.VariableIds],
            FurniSources = [.. _wiredData.FurniSources],
            PlayerSources = [.. _wiredData.PlayerSources],
            DefinitionSpecifics = [.. _wiredData.DefinitionSpecifics],
            TypeSpecifics = [.. _wiredData.TypeSpecifics],
        };

        held.AttatchRules(GetIntParamRules(), GetIntParamTailRule());

        return new WiredHeldConfig(
            held,
            KeepsFurniSnapshot ? GetFurniSnapshot() : null,
            KeepsWallSnapshot ? GetWallSnapshot() : null
        );
    }

    /// <summary>
    /// Runs <paramref name="run"/> with the box configured as <paramref name="held"/>, then puts
    /// the box's saved configuration back. Nothing the run changes on the held copy is stored.
    /// </summary>
    internal async Task<T> RunWithConfigAsync<T>(
        WiredHeldConfig held,
        Func<Task<T>> run,
        CancellationToken ct
    )
    {
        var saved = _wiredData;

        _wiredData = held.Data;
        _runsHeldConfig = true;

        try
        {
            await FillInternalDataAsync(ct);
            UseHeldSnapshots(held);

            return await run();
        }
        finally
        {
            _wiredData = saved;
            _runsHeldConfig = false;

            await FillInternalDataAsync(ct);
        }
    }

    /// <summary>
    /// The box as saved, for a share add-on to pass on as one of <paramref name="category"/>;
    /// null while it is not loaded.
    /// </summary>
    public SharedWiredVariableAddonSnapshot? ToSharedAddon(WiredVariableAddonCategories category) =>
        _wiredData is null
            ? null
            : new SharedWiredVariableAddonSnapshot
            {
                BoxId = ObjectId.Value,
                LogicType = _ctx.Definition.LogicName,
                Category = category,
                IntParams = [.. _wiredData.IntParams],
                StringParam = _wiredData.StringParam ?? string.Empty,
                VariableIds = [.. _wiredData.VariableIds],
            };

    /// <summary>
    /// Makes this box a copy of <paramref name="addon"/>, an add-on of another room, and loads
    /// it: its params are checked by this room's rules as a save here would be, and variable ids
    /// this room does not have are dropped.
    /// </summary>
    public Task ImportWiredAsync(SharedWiredVariableAddonSnapshot addon, CancellationToken ct)
    {
        _importedFrom = RoomObjectId.Parse(addon.BoxId);
        _wiredData = new WiredData
        {
            IntParams = [.. addon.IntParams],
            StringParam = addon.StringParam,
            VariableIds = [.. addon.VariableIds],
        };
        _wiredData.AttatchRules(GetIntParamRules(), GetIntParamTailRule());

        return LoadWiredAsync(ct);
    }

    /// <summary>The box's activation flash: Habbo flips most boxes between 0 and 1 each time they act.</summary>
    public virtual Task FlashActivationStateAsync(CancellationToken ct) =>
        WiredSystem.SetFlashStateAsync(_ctx.RoomObject, GetState() == 1 ? 0 : 1);

    /// <summary>
    /// Flips the box between two states, landing on <paramref name="first"/> from any other: how
    /// Habbo flashes boxes whose resting state is not 0 (selectors, variable boxes).
    /// </summary>
    protected Task FlashWithinAsync(int first, int second) =>
        WiredSystem.SetFlashStateAsync(_ctx.RoomObject, GetState() == first ? second : first);

    // The picked furni that are still in the room, worked out again only when the box's picks
    // (a new list is stored on every save) or the room's furni have changed since. Every trigger
    // match and every selection reads them, and each read used to rebuild and compare them.
    private readonly ValidatedStuffIds _stuffIds = new();
    private readonly ValidatedStuffIds _stuffIds2 = new();

    /// <summary>The picked furni still in the room. Read-only: the list is shared between reads.</summary>
    public List<int> GetStuffIds()
    {
        var stuffIds = _stuffIds.Get(_wiredData.StuffIds, this);

        if (!ReferenceEquals(stuffIds, _wiredData.StuffIds))
        {
            _wiredData.StuffIds = stuffIds;
            _stuffIds.Adopt(stuffIds);
            _snapshot = null;

            _wiredData.MarkDirty();
        }

        return stuffIds;
    }

    /// <summary>The second slot's picked furni still in the room, as <see cref="GetStuffIds"/>.</summary>
    public List<int> GetStuffIds2()
    {
        var stuffIds = _stuffIds2.Get(_wiredData.StuffIds2, this);

        if (!ReferenceEquals(stuffIds, _wiredData.StuffIds2))
        {
            _wiredData.StuffIds2 = stuffIds;
            _stuffIds2.Adopt(stuffIds);
            _snapshot = null;

            _wiredData.MarkDirty();
        }

        return stuffIds;
    }

    /// <summary>Whether this furni is among the box's picks, in either slot.</summary>
    public bool Picks(RoomObjectId furniId) =>
        GetStuffIds().Contains(furniId.Value) || GetStuffIds2().Contains(furniId.Value);

    /// <summary>
    /// One slot's validated picks, kept against the stored list they came from and the room's
    /// furni version. When validation keeps the stored list as it is, the stored list itself is
    /// the answer, so nothing is written back.
    /// </summary>
    private sealed class ValidatedStuffIds
    {
        private List<int>? _source;
        private List<int> _valid = [];
        private long _itemsVersion = -1;

        public List<int> Get(List<int> stored, FurnitureWiredLogic box)
        {
            var itemsVersion = box.FurniModule.ItemsVersion;

            if (ReferenceEquals(stored, _source) && itemsVersion == _itemsVersion)
                return _valid;

            box.GetValidStuffIds(stored, out var valid);

            _source = stored;
            _valid = stored.SequenceEqual(valid) ? stored : valid;
            _itemsVersion = itemsVersion;

            return _valid;
        }

        /// <summary>The validated list has become the stored one, so it is its own source now.</summary>
        public void Adopt(List<int> stored) => _source = stored;
    }

    public virtual List<IWiredParamRule> GetIntParamRules() => [];

    public virtual IWiredParamRule? GetIntParamTailRule() => null;

    public virtual int GetMaxVariableIds() => 0;

    public virtual List<WiredFurniSourceType[]> GetAllowedFurniSources() => [];

    public virtual List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [];

    public virtual List<Type> GetDefinitionSpecificTypes() => [];

    public virtual List<Type> GetTypeSpecificTypes() => [];

    public virtual bool SupportsAdvancedMode() => true;

    /// <summary>
    /// The room role needed to save this box, on top of the room's wired modify permission.
    /// Boxes that hand out things of value outside the room raise it.
    /// </summary>
    public virtual RoomControllerType MinimumControllerLevelToSave => RoomControllerType.None;

    public virtual List<WiredVariableContextSnapshot> GetWiredContextSnapshots() => [];

    /// <summary>
    /// The user sources the editor offers: the box's own, and after the triggering user of each
    /// slot that has one, the users a trigger on the same stack names
    /// (<see cref="IWiredUserSourceProvider"/>).
    /// </summary>
    public List<WiredPlayerSourceType[]> GetOfferedPlayerSources()
    {
        var allowed = GetAllowedPlayerSources();
        var provided = FurniModule
            .GetFloorItemsOnTile(_ctx.GetTileIdx())
            .Select(item => item.Logic)
            .OfType<IWiredUserSourceProvider>()
            .SelectMany(trigger => trigger.ProvidedUserSources)
            .Distinct()
            .ToList();

        if (provided.Count == 0)
            return allowed;

        return
        [
            .. allowed.Select(slot =>
            {
                var index = System.Array.IndexOf(slot, WiredPlayerSourceType.TriggeredUser);

                if (index < 0)
                    return slot;

                var extra = provided.Where(x => !slot.Contains(x));

                return (WiredPlayerSourceType[])
                    [.. slot[..(index + 1)], .. extra, .. slot[(index + 1)..]];
            }),
        ];
    }

    // The sources of each slot, worked out again only when the stored list is another one (a
    // save, a load and a held configuration each store a new list; none changes one in place).
    // Every selection a box resolves reads them, several times per stack run, and each read
    // used to build the box's allowed sets, its defaults and the answer over again.
    private readonly ResolvedSources<WiredFurniSourceType> _furniSources = new();
    private readonly ResolvedSources<WiredPlayerSourceType> _playerSources = new();

    /// <summary>The furni sources of each slot. Read-only: the list is shared between reads.</summary>
    public List<WiredFurniSourceType[]> GetFurniSources() =>
        _furniSources.Get(_wiredData.FurniSources, GetDefaultFurniSources);

    /// <summary>The user sources of each slot. Read-only: the list is shared between reads.</summary>
    public List<WiredPlayerSourceType[]> GetPlayerSources() =>
        _playerSources.Get(_wiredData.PlayerSources, GetDefaultPlayerSources);

    /// <summary>
    /// One entry per slot the box declares: what is stored for the slot, or the slot's default.
    /// A box that was never saved stores no sources at all, so the stored list is often shorter.
    /// </summary>
    private sealed class ResolvedSources<T>
    {
        private List<T[]>? _stored;
        private List<T[]> _resolved = [];

        public List<T[]> Get(List<T[]> stored, Func<List<T[]>> defaultsOf)
        {
            if (ReferenceEquals(stored, _stored))
                return _resolved;

            var defaults = defaultsOf();
            var sources = new List<T[]>(defaults.Count);

            for (var index = 0; index < defaults.Count; index++)
                sources.Add(
                    index < stored.Count && stored[index] is { } chosen ? chosen : defaults[index]
                );

            _stored = stored;
            _resolved = sources;

            return sources;
        }
    }

    public List<WiredFurniSourceType[]> GetDefaultFurniSources() =>
        [.. GetAllowedFurniSources().Select(x => new[] { x[0] })];

    public List<WiredPlayerSourceType[]> GetDefaultPlayerSources() =>
        [.. GetAllowedPlayerSources().Select(x => new[] { x[0] })];

    // Both lists hold exactly the declared types once the box has loaded (NormalizeSpecifics).
    public List<object> GetDefinitionSpecifics() => [.. _wiredData.DefinitionSpecifics];

    /// <summary>
    /// What the client is told, which is what was stored unless a box computes it: a value the
    /// client reads but never sends back is declared by the box, not kept with it.
    /// </summary>
    public virtual List<object> GetTypeSpecifics() => [.. _wiredData.TypeSpecifics];

    /// <summary>
    /// The stored specifics as the types the box declares: one entry per declared type, the
    /// stored value where it fits and the type's default where it does not. A box that was
    /// never saved stores none, and JSON hands the rest back as untyped elements, so without
    /// this a delay or an invert switch was read by index into nothing, or lost on the first
    /// room load after it was saved.
    /// </summary>
    private static List<object> NormalizeSpecifics(List<object> stored, List<Type> specTypes)
    {
        var specifics = new List<object>(specTypes.Count);

        for (var index = 0; index < specTypes.Count; index++)
        {
            specifics.Add(
                index < stored.Count
                && TryReadSpecific(stored[index], specTypes[index], out var specific)
                    ? specific
                    : CreateDefaultSpecific(specTypes[index])
            );
        }

        return specifics;
    }

    private static bool TryReadSpecific(object? stored, Type specType, out object specific)
    {
        specific = stored!;

        if (stored is null)
            return false;

        if (specType.IsInstanceOfType(stored))
            return true;

        if (stored is not JsonElement element)
            return false;

        switch (element.ValueKind)
        {
            case JsonValueKind.Number
                when specType == typeof(int) && element.TryGetInt32(out var i):
                specific = i;

                return true;
            case JsonValueKind.Number
                when specType == typeof(byte) && element.TryGetByte(out var b):
                specific = b;

                return true;
            case JsonValueKind.True or JsonValueKind.False when specType == typeof(bool):
                specific = element.GetBoolean();

                return true;
            case JsonValueKind.String when specType == typeof(string):
                specific = element.GetString() ?? string.Empty;

                return true;
            default:
                return false;
        }
    }

    public virtual List<int> GetDefaultIntParams()
    {
        var ints = new List<int>();

        foreach (var rule in GetIntParamRules())
            ints.Add(rule.DefaultValue);

        return ints;
    }

    public virtual async Task<bool> ApplyWiredUpdateAsync(
        ActionContext ctx,
        UpdateWiredMessage update,
        CancellationToken ct
    )
    {
        try
        {
            update = update with
            {
                StuffIds = WithoutUnsignedWallIds(update.StuffIds),
                StuffIds2 = WithoutUnsignedWallIds(update.StuffIds2),
            };

            var intParams = new List<int>();
            var stringParam = SanitizeStringParam(update.StringParam);
            var stuffIds = new List<int>();
            var stuffIds2 = new List<int>();
            var variableIds = new List<string>();
            var furniSources = new List<WiredFurniSourceType[]>();
            var playerSources = new List<WiredPlayerSourceType[]>();
            var definitionSpecifics = new List<object>();
            var typeSpecifics = new List<object>();

            if (TryNormalizeIntParams(update.IntParams, out var normalizedIntParams))
            {
                intParams = normalizedIntParams;
            }
            else
            {
                return false;
            }

            if (GetValidVariableIds(update.VariableIds, out var validVariableIds))
                variableIds = [.. validVariableIds.Select(x => x.ToString())];

            var index = 0;
            var validFurniSources = GetAllowedFurniSources();
            var defaultFurniSources = GetDefaultFurniSources();

            // A source for a slot the box does not have is refused, not dropped (official client
            // capture 2026-10-25, W4 lab selector.1.E11: Furni Picks, which has no furni slot,
            // saved with [100] -> invalid_furni_source_count 5/5).
            if (update.FurniSources.Count > defaultFurniSources.Count)
                throw new WiredSaveRefusedException(WiredSaveErrors.INVALID_FURNI_SOURCE_COUNT);

            foreach (var source in defaultFurniSources)
            {
                WiredFurniSourceType[]? sourceTypes = source;

                if (index < update.FurniSources.Count && update.FurniSources[index] is { } proposed)
                {
                    RefuseUnofferedSources(
                        proposed,
                        validFurniSources[index],
                        WiredSaveErrors.INVALID_FURNI_SOURCE
                    );

                    // Only sources this box offers survive; with none left the default stands.
                    var allowed = proposed
                        .Where(validFurniSources[index].Contains)
                        .Take(source.Length)
                        .ToArray();

                    if (allowed.Length > 0)
                        sourceTypes = allowed;
                }

                furniSources.Add(sourceTypes);
                index++;
            }

            // Checked against the slots as saved: a slot refuses only picks it reads.
            RefuseUnpickableFurni(update.StuffIds, secondary: false, furniSources);
            RefuseUnpickableFurni(update.StuffIds2, secondary: true, furniSources);

            if (GetValidStuffIds(update.StuffIds, out var validStuffIds))
                stuffIds = validStuffIds;

            if (GetValidStuffIds(update.StuffIds2, out var validStuffIds2))
                stuffIds2 = validStuffIds2;

            index = 0;
            var validPlayerSources = GetOfferedPlayerSources();

            foreach (var source in GetDefaultPlayerSources())
            {
                WiredPlayerSourceType[]? sourceTypes = source;

                if (
                    index < update.PlayerSources.Count
                    && update.PlayerSources[index] is { } proposed
                )
                {
                    RefuseUnofferedSources(
                        proposed,
                        validPlayerSources[index],
                        WiredSaveErrors.INVALID_USER_SOURCE
                    );

                    // Only sources this box offers survive; with none left the default stands.
                    var allowed = proposed
                        .Where(validPlayerSources[index].Contains)
                        .Take(source.Length)
                        .ToArray();

                    if (allowed.Length > 0)
                        sourceTypes = allowed;
                }

                playerSources.Add(sourceTypes);
                index++;
            }

            index = 0;

            foreach (var specType in GetDefinitionSpecificTypes())
            {
                object specific = default!;

                specific =
                    index < update.DefinitionSpecifics.Count
                    && update.DefinitionSpecifics[index] is { } sent
                    && specType.IsInstanceOfType(sent)
                        ? sent
                        : CreateDefaultSpecific(specType);

                definitionSpecifics.Add(specific);
                index++;
            }

            index = 0;

            foreach (var specType in GetTypeSpecificTypes())
            {
                object specific = default!;

                specific =
                    index < update.TypeSpecifics.Count
                    && update.TypeSpecifics[index] is { } sent
                    && specType.IsInstanceOfType(sent)
                        ? sent
                        : CreateDefaultSpecific(specType);

                typeSpecifics.Add(specific);
                index++;
            }

            _wiredData.IntParams = intParams;
            _wiredData.StringParam = await StoredStringParamAsync(stringParam, ct);
            _wiredData.StuffIds = stuffIds;
            _wiredData.StuffIds2 = stuffIds2;
            _wiredData.VariableIds = variableIds;
            _wiredData.FurniSources = furniSources;
            _wiredData.PlayerSources = playerSources;
            _wiredData.DefinitionSpecifics = definitionSpecifics;
            _wiredData.TypeSpecifics = typeSpecifics;

            _wiredData.MarkDirty();

            // The editor reopened straight after a save, and a stack run before the wired tick
            // reloads this box, read the snapshot: it has to be this save, not the one before.
            _snapshot = null;

            if (KeepsFurniSnapshot)
                CaptureFurniSnapshot(stuffIds);

            await OnWiredStackChangedAsync(ctx, [_ctx.GetTileIdx()], ct);

            return true;
        }
        catch (WiredSaveRefusedException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "Failed to apply a wired update to item {ItemId} in room {RoomId} for player {PlayerId}",
                _ctx.ObjectId,
                _ctx.RoomId,
                ctx.PlayerId
            );

            return false;
        }
    }

    /// <summary>
    /// Longest text this box stores, for a box whose editor writes its text from one input.
    /// The client caps every input itself, so anything longer did not come from the editor;
    /// boxes with a smaller input override this, and a box with no input returns 0. A box
    /// whose text is several inputs, or a text area of so many lines, lists them in
    /// <see cref="GetTextFields"/> instead.
    /// </summary>
    protected virtual int GetStringParamMaxLength() => WiredConfig.StringParamMaxLength;

    /// <summary>
    /// The inputs the box's editor writes into its text, in order, joined by
    /// <see cref="WiredTextField.SEPARATOR"/>: one of <see cref="GetStringParamMaxLength"/>
    /// characters unless the box lists its own (a bot's name of 32 and its message of 400
    /// characters on 8 lines).
    /// </summary>
    protected virtual IReadOnlyList<WiredTextField> GetTextFields() =>
        [new WiredTextField(GetStringParamMaxLength())];

    /// <summary>
    /// The text as it is stored: control characters dropped (tab and line breaks stay, boxes
    /// use them as separators) and each of <see cref="GetTextFields"/> cut to its characters
    /// and lines, so a long name cannot push the message after it out. A separator past the
    /// last input stays part of that input.
    /// </summary>
    protected string SanitizeStringParam(string? proposed)
    {
        if (string.IsNullOrEmpty(proposed))
            return string.Empty;

        var fields = GetTextFields();
        var parts = proposed.Split(WiredTextField.SEPARATOR, Math.Max(1, fields.Count));
        var builder = new StringBuilder(
            Math.Min(proposed.Length, WiredConfig.StringParamMaxLength)
        );

        for (var i = 0; i < parts.Length && i < fields.Count; i++)
        {
            if (i > 0)
                builder.Append(WiredTextField.SEPARATOR);

            AppendTextField(builder, parts[i], fields[i]);
        }

        return builder.ToString();
    }

    private static void AppendTextField(StringBuilder builder, string text, WiredTextField field)
    {
        var length = 0;
        var lines = 1;
        var previous = '\0';

        foreach (var c in text)
        {
            if (length >= field.MaxLength)
                break;

            if (char.IsControl(c) && c is not ('\t' or '\n' or '\r'))
                continue;

            // A line ends at a line break; "\r\n" is one.
            if (c is '\r' || (c is '\n' && previous is not '\r'))
            {
                if (field.MaxLines > 0 && lines >= field.MaxLines)
                    break;

                lines++;
            }

            builder.Append(c);
            length++;
            previous = c;
        }
    }

    /// <summary>
    /// The text as this box keeps it, from the sanitized text of a save: as sent unless the box
    /// stores its own form of it (Bot Change Figure keeps the figure as the bot may wear it).
    /// </summary>
    protected virtual Task<string> StoredStringParamAsync(
        string stringParam,
        CancellationToken ct
    ) => Task.FromResult(stringParam);

    /// <summary>The text the box was saved with, trimmed; empty when there is none.</summary>
    protected string GetStringParam() => _wiredData.StringParam?.Trim() ?? string.Empty;

    /// <summary>Whether this box's text writes <c>$(trigger_text)</c>, the full text of the message that triggered it.</summary>
    public virtual bool UsesTriggerText() =>
        GetStringParam().Contains(WiredPlaceholderText.TriggerTextToken, StringComparison.Ordinal);

    /// <summary>
    /// A group's id as the group boxes store it: the number, written plainly ("007" as "7"), or
    /// nothing when it is no 64-bit number ("abc", " 5 "), which is the room's own group
    /// (official client capture 2026-12-23).
    /// </summary>
    protected static string StoredGroupIdText(string text) =>
        TryReadGroupIdText(text, out var id)
            ? id.ToString(CultureInfo.InvariantCulture)
            : string.Empty;

    /// <summary>
    /// The group the text names, or the room's own when it names none; null when there is no such
    /// group. That a number no group can have is not the room's own is an inference.
    /// </summary>
    protected GuildId? GetGroupIdParam()
    {
        if (!TryReadGroupIdText(GetStringParam(), out var id))
            return State.RoomSnapshot?.Guild?.GuildId;

        return id is > 0 and <= int.MaxValue ? GuildId.Parse((int)id) : null;
    }

    private static bool TryReadGroupIdText(string text, out long id) =>
        long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out id);

    /// <summary>
    /// How every box compares a name it was given with an avatar's or a bot's: ordinal, case
    /// ignored. One rule, so the same name cannot match in one box and not in another, or on
    /// one server's locale and not another's.
    /// </summary>
    protected static StringComparer NameComparer => WiredNameList.Comparer;

    /// <summary>Whether two names are the same name, by <see cref="NameComparer"/>.</summary>
    protected static bool NamesMatch(string? a, string? b) => NameComparer.Equals(a, b);

    /// <summary>
    /// The characters a bot box's bot name field takes: every bot trigger's and bot effect's
    /// editor builds it as <c>TextInputParam("", 32, ...)</c> (habbo-js <c>wired_setup</c>).
    /// </summary>
    protected const int BOT_NAME_MAX_LENGTH = 32;

    /// <summary>
    /// Whether the box's text names this bot, as the bot boxes read a name: as saved, nothing
    /// trimmed, case ignored; an empty text names no bot.
    /// </summary>
    protected bool NamesBot(string? botName) =>
        _wiredData.StringParam is { Length: > 0 } name && NamesMatch(botName, name);

    /// <summary>
    /// Whether the bots of user slot <paramref name="slot"/> are the one named in the box. A
    /// selector's bots are not known before the stack runs, so for a trigger that source does
    /// not narrow which bot fires it; only a name does.
    /// </summary>
    protected bool IsBotByName(int slot)
    {
        var sources = GetPlayerSources();

        return slot >= sources.Count || sources[slot].Contains(WiredPlayerSourceType.BotByName);
    }

    private static object CreateDefaultSpecific(Type specType) =>
        specType == typeof(string) ? string.Empty : Activator.CreateInstance(specType)!;

    /// <summary>The most ints a save may carry; a box whose editor sends more says so.</summary>
    protected virtual int GetMaxIntParams() => WiredConfig.MaxIntParams;

    /// <summary>
    /// How many of the fixed int params a save or a stored box must carry. A client release
    /// that adds params at the end of a box (WIN63-202610121624: "same holder" and the reference
    /// target of the variable boxes, the Variable Changed trigger's mode) leaves every box saved
    /// before it one short; those take the new params' defaults instead of failing the rules and
    /// losing everything else they held. The AS3 editors read them the same way
    /// (<c>intParams.length > 6 &amp;&amp; intParams[6] != 0</c>).
    /// </summary>
    protected virtual int GetRequiredIntParamCount() => GetIntParamRules().Count;

    /// <summary>
    /// The ints a save is stored with: each checked by its rule, those left out given their
    /// defaults. A box without a tail rule takes ints past its rules and drops them, as Habbo
    /// does: Show Message saved with a fourth int opened with three (official client capture
    /// 2026-12-21, qlab-ctx29 e1), and a room variable took two ints where its editor writes one
    /// (wlab7/2). More than <see cref="GetMaxIntParams"/> are refused.
    /// </summary>
    protected virtual bool TryNormalizeIntParams(List<int> proposed, out List<int> normalized)
    {
        normalized = [];

        var fixedRules = GetIntParamRules();
        var tailRule = GetIntParamTailRule();
        var min = fixedRules.Count;
        var max = Math.Max(min, GetMaxIntParams());

        if (proposed.Count > max)
            return false;

        if (tailRule is null)
        {
            if (proposed.Count < GetRequiredIntParamCount())
                return false;

            for (var i = 0; i < fixedRules.Count; i++)
            {
                var rule = fixedRules[i];

                if (i >= proposed.Count)
                {
                    normalized.Add(rule.DefaultValue);

                    continue;
                }

                var v = proposed[i];

                if (!rule.IsValid(v))
                    return RefuseInvalidParam(rule);

                try
                {
                    normalized.Add(rule.Sanitize(v));
                }
                catch (Exception ex)
                {
                    LogWiredDataFault(ex);
                    normalized.Add(fixedRules[i].DefaultValue);
                }
            }

            return true;
        }

        if (proposed.Count < min)
            return false;

        for (int i = 0; i < fixedRules.Count; i++)
        {
            var rule = fixedRules[i];
            var v = i < proposed.Count ? proposed[i] : rule.DefaultValue;

            if (i < proposed.Count && !rule.IsValid(v))
                return RefuseInvalidParam(rule);

            normalized.Add(rule.Sanitize(v));
        }

        for (int i = fixedRules.Count; i < proposed.Count; i++)
        {
            var v = proposed[i];

            if (!tailRule.IsValid(v))
                return RefuseInvalidParam(tailRule);

            normalized.Add(tailRule.Sanitize(v));
        }

        return true;
    }

    /// <summary>
    /// A save naming a source its slot does not offer is refused, as Habbo does (official client
    /// capture 2026-10-22: a bot box's users slot saved with 100 or its bots slot with 900 ->
    /// <c>wiredfurni.error.invalid_user_source</c>; Condition Evaluation's furni slot with 900 ->
    /// <c>wiredfurni.error.invalid_furni_source</c>).
    /// </summary>
    private void RefuseUnofferedSources<T>(T[] proposed, T[] offered, string errorKey)
    {
        if (proposed.Any(x => !offered.Contains(x)))
            throw new WiredSaveRefusedException(errorKey);
    }

    /// <summary>
    /// A param its rule refuses fails the save: with the rule's hotel text when it has one
    /// (<see cref="IWiredParamRule.ErrorKey"/>), otherwise with the generic one.
    /// </summary>
    private static bool RefuseInvalidParam(IWiredParamRule rule) =>
        rule.ErrorKey is { } errorKey ? throw new WiredSaveRefusedException(errorKey) : false;

    /// <summary>
    /// <see cref="TryNormalizeIntParams"/> for what the box has stored: a rule that names its
    /// refusal for a save has nobody to tell here, and the box starts over from its defaults as
    /// for any other rule. The refusal left the box half loaded, and saving it again stored nothing.
    /// </summary>
    private bool TryNormalizeStoredIntParams(out List<int> normalized)
    {
        try
        {
            return TryNormalizeIntParams(_wiredData.IntParams, out normalized);
        }
        catch (WiredSaveRefusedException)
        {
            normalized = [];

            return false;
        }
    }

    /// <summary>
    /// Whether this box may pick the furni at all, whatever its source is. Only for a box Habbo
    /// refuses the pick on under every source (Condition Evaluation, official client capture
    /// 2026-12-14) or that has no furni source (Link Speaker); it names the hotel's refusal in
    /// <see cref="PickRefusedErrorKey"/>, a save picking anything else is refused with it, and a
    /// stored pick of anything else is dropped. A box with a source that takes one kind of furni
    /// (counters, click tiles, chests, contracts) uses <see cref="RefusePickInSlot"/> instead.
    /// </summary>
    protected virtual bool CanPickFurni(IRoomItem item) => true;

    /// <summary>
    /// Whether the editor lets this box pick wall furni too (the client's <c>allowWallFurni</c>).
    /// Habbo lets only the boxes that work on any furni's state, position, type or variables do
    /// so (Toggle State, Move and Rotate, Give Variable, Furni With Variable, State Changed, ...)
    /// and refuses it to every other box (official client captures of the box editors,
    /// WIN63-202610121709 to 202610151745); <see cref="Configuration.WiredConfig.AllowWallFurni"/> off refuses
    /// it to all. A wall item a box may not pick is dropped from what it saves.
    /// </summary>
    protected virtual bool AllowsWallFurni => false;

    private bool MayPickWallFurni => AllowsWallFurni && WiredConfig.AllowWallFurni;

    /// <summary>The <c>wiredfurni.error.require_*</c> text for a pick <see cref="CanPickFurni"/> refuses.</summary>
    protected virtual string? PickRefusedErrorKey => null;

    /// <summary>
    /// The <c>wiredfurni.error.require_*</c> text a furni slot refuses the furni with, or null
    /// when the slot takes it. For boxes whose slots take different furni (Send Signal: antennas,
    /// then any furni to forward); a save is refused only for a pick list a slot reads as saved,
    /// and picks stored before are left as they are. Null stands for a picked furni that is not in
    /// the room: a slot that takes one kind of furni refuses it as it does a wrong one (official
    /// client capture 2026-12-17, ten boxes: the four triggers and effects of wired windows, both
    /// counter effects, Counter Reaches Set Time, User Clicks Tile, Send and Receive Signal),
    /// where a slot that takes any furni saves the box without it (Move and Rotate, Walks On Furni).
    /// </summary>
    protected virtual string? RefusePickInSlot(int slot, IRoomItem? item) => null;

    private void RefuseUnpickableFurni(
        List<int> proposed,
        bool secondary,
        List<WiredFurniSourceType[]> furniSources
    )
    {
        foreach (var proposedId in proposed)
        {
            FurniModule.TryGetItem(WiredFurniIds.FromClient(FurniModule, proposedId), out var item);

            // Temporary ids are handed out again, so a stored pick could later name another furni.
            // That every box refuses them is inferred from Habbo's text ("Can not select
            // temporary furni in Wired.").
            if (item is { IsTemporary: true })
                throw new WiredSaveRefusedException(WiredSaveErrors.TEMP_FURNI_NOT_ALLOWED);

            if (item is not null && !CanPickFurni(item))
                throw new WiredSaveRefusedException(PickRefusedErrorKey ?? WiredSaveErrors.GENERIC);

            for (var slot = 0; slot < furniSources.Count; slot++)
            {
                if (
                    ReadsPickList(furniSources[slot], secondary)
                    && RefusePickInSlot(slot, item) is { } errorKey
                )
                    throw new WiredSaveRefusedException(errorKey);
            }
        }
    }

    private static bool ReadsPickList(WiredFurniSourceType[] sources, bool secondary) =>
        secondary
            ? sources.Contains(WiredFurniSourceType.SecondaryItems)
            : sources.Any(x =>
                x is WiredFurniSourceType.SelectedItems or WiredFurniSourceType.SnapshotItems
            );

    /// <summary>
    /// A slot picking more furni than the editor's limit refuses the whole save, as Habbo does
    /// (official client capture 2026-10-24: Chase with 21 of 20 picks stored nothing; the editor
    /// itself stops picking at the limit, <c>UserDefinedRoomEventsCtrl.as:211</c>). Inference: the
    /// picks are counted as sent and the second slot is held to the same limit.
    /// </summary>
    internal static bool PicksOverLimit(UpdateWiredMessage update, int limit) =>
        update.StuffIds.Count > limit || update.StuffIds2.Count > limit;

    /// <summary>
    /// The client names a wall item by its negative id; a pick that names one by its positive id
    /// is saved without it (official client capture 2026-10-24, W3 lab addon.19.B4: a crafted
    /// save of Furni Name Placeholder with a wall item's positive id stored no pick, 2/2).
    /// </summary>
    private List<int> WithoutUnsignedWallIds(List<int> proposed) =>
        proposed.Any(id =>
            id > 0 && FurniModule.TryGetItem(id, out var item) && item is IRoomWallItem
        )
            ?
            [
                .. proposed.Where(id =>
                    id <= 0
                    || !FurniModule.TryGetItem(id, out var item)
                    || item is not IRoomWallItem
                ),
            ]
            : proposed;

    protected virtual bool GetValidStuffIds(List<int> proposed, out List<int> stuffIds)
    {
        stuffIds = [];

        var limit = WiredConfig.SelectedItemsLimit;
        var seen = new HashSet<int>();

        foreach (var proposedId in proposed)
        {
            if (stuffIds.Count >= limit)
                break;

            var id = WiredFurniIds.FromClient(FurniModule, proposedId);

            if (
                !FurniModule.TryGetItem(id, out var item)
                || !CanPickFurni(item)
                || (item is IRoomWallItem && !MayPickWallFurni)
                || !seen.Add(id)
            )
                continue;

            stuffIds.Add(id);
        }

        return true;
    }

    private static readonly WiredVariableId NO_VARIABLE = new(0);

    /// <summary>The client's "no variable" (<c>WiredVariable.NONE</c>), and the "0" Habbo answers with for one.</summary>
    private const string CLIENT_NO_VARIABLE = "n";

    /// <summary>
    /// The editor is sent one id per variable slot, "0" for an empty one, picked or not: every
    /// official editor-open capture of a box holds as many as the box has slots (Has Variable
    /// ["0"] fresh 2026-10-24T08-25-21, ["&lt;id&gt;"] saved 2026-10-24T11-19-29; Filter Furni By
    /// Variable ["0","0"] fresh 2026-10-24T12-55-57, ["&lt;id&gt;","0"] saved 2026-10-24T12-56-42).
    /// </summary>
    private List<WiredVariableId> OnePerVariableSlot(List<WiredVariableId> ids)
    {
        for (var slot = ids.Count; slot < GetMaxVariableIds(); slot++)
            ids.Add(NO_VARIABLE);

        return ids;
    }

    protected static bool IsEmptyVariableSlot(string id) =>
        (id == CLIENT_NO_VARIABLE)
        || (WiredVariableId.TryParse(id, out var parsed) && (parsed == NO_VARIABLE));

    /// <summary>
    /// Set by a box whose variable ids mean something by position (override min, override max,
    /// audience; spawn variable, value variable). Every slot is then kept, an empty or unknown
    /// id as "none" (id 0, which the serializer writes as an empty string), instead of being
    /// dropped: dropping one would slide the next variable into its place.
    /// </summary>
    protected virtual bool HasPositionalVariableIds => false;

    /// <summary>
    /// The variable ids a box keeps from <paramref name="proposed"/>: known variables, by their
    /// current id. With <paramref name="keepRemoved"/> (what a saved box stores and opens with) an
    /// id whose variable box was picked up stays as it was: Habbo's referencing boxes still opened
    /// with the picked-up variable's id (official client capture 2026-10-24, WIN63-202610201032,
    /// wired matrix variable.0.R2 / variable.2.R2).
    /// </summary>
    protected virtual bool GetValidVariableIds(
        List<string> proposed,
        out List<WiredVariableId> variableIds,
        bool keepRemoved = false
    )
    {
        variableIds = [];

        var max = GetMaxVariableIds();

        if (HasPositionalVariableIds)
        {
            for (var slot = 0; slot < max; slot++)
            {
                if (
                    slot >= proposed.Count
                    || !WiredVariableId.TryParse(proposed[slot], out var slotId)
                )
                {
                    variableIds.Add(NO_VARIABLE);

                    continue;
                }

                variableIds.Add(
                    WiredSystem.GetVariableById(slotId) is { } slotVariable
                        ? slotVariable.GetVarSnapshot().VariableId
                    : keepRemoved ? slotId
                    : NO_VARIABLE
                );
            }

            return true;
        }

        foreach (var id in proposed)
        {
            if (variableIds.Count >= max)
                break;

            // An empty slot keeps its place: the client writes "n" for one (WiredVariable.NONE,
            // VariablePickerPreset.finalizeSelection) and Habbo stores and echoes it as "0", so a
            // value-mode Give Variable ["303135","n"] reopens as ["303135","0"] (official client
            // capture, WIN63-202610121709). Dropping it would slide a later variable into its slot.
            if (IsEmptyVariableSlot(id))
            {
                variableIds.Add(NO_VARIABLE);

                continue;
            }

            if (!WiredVariableId.TryParse(id, out var variableId))
                continue;

            // An id saved before built-in variables took Habbo's fixed ids is stored as the new one.
            if (WiredSystem.GetVariableById(variableId) is { } variable)
                variableId = variable.GetVarSnapshot().VariableId;
            else if (!keepRemoved)
                continue;

            if (variableIds.Contains(variableId))
                continue;

            variableIds.Add(variableId);
        }

        return true;
    }

    protected virtual Task FillInternalDataAsync(CancellationToken ct)
    {
        _snapshot = null;
        ForgetReadSnapshots();

        if (_wiredData is null)
        {
            if (
                _ctx.RoomObject.ExtraData.TryGetSection(
                    ExtraDataSectionType.WIRED,
                    out var wiredDataElement
                )
            )
            {
                _wiredData = wiredDataElement.Deserialize<WiredData>() ?? new WiredData();
            }
            else
            {
                _wiredData = new WiredData();
            }

            _wiredData.AttatchRules(GetIntParamRules(), GetIntParamTailRule());
        }

        if (TryNormalizeStoredIntParams(out var normalizedIntParams))
        {
            if (!_wiredData.IntParams.SequenceEqual(normalizedIntParams))
            {
                _wiredData.IntParams = normalizedIntParams;
                _wiredData.MarkDirty();
            }
        }
        else
        {
            // Stored params no longer fit the rules (a rule was tightened, or the row was edited
            // by hand). They never reach the box unchecked: it starts over from its defaults. A
            // box never saved has none stored, and taking its defaults is not news.
            if (_wiredData.IntParams.Count > 0)
                Logger.LogWarning(
                    "Wired item {ItemId} in room {RoomId} held int params that fail its rules; reset to defaults",
                    _ctx.ObjectId,
                    _ctx.RoomId
                );

            _wiredData.IntParams = GetDefaultIntParams();
            _wiredData.MarkDirty();
        }

        var storedString = SanitizeStringParam(_wiredData.StringParam);

        if (!string.Equals(storedString, _wiredData.StringParam, StringComparison.Ordinal))
        {
            _wiredData.StringParam = storedString;
            _wiredData.MarkDirty();
        }

        if (GetValidStuffIds(_wiredData.StuffIds, out var stuffIds))
        {
            if (!_wiredData.StuffIds.SequenceEqual(stuffIds))
            {
                _wiredData.StuffIds = stuffIds;

                _wiredData.MarkDirty();
            }
        }

        if (GetValidStuffIds(_wiredData.StuffIds2, out var stuffIds2))
        {
            if (!_wiredData.StuffIds2.SequenceEqual(stuffIds2))
            {
                _wiredData.StuffIds2 = stuffIds2;

                _wiredData.MarkDirty();
            }
        }

        if (GetValidVariableIds(_wiredData.VariableIds, out var variableIds, keepRemoved: true))
        {
            var variableIdStrings = variableIds.Select(x => x.ToString()).ToList();

            if (!_wiredData.VariableIds.SequenceEqual(variableIdStrings))
            {
                _wiredData.VariableIds = variableIdStrings;

                _wiredData.MarkDirty();
            }
        }

        var definitionSpecifics = NormalizeSpecifics(
            _wiredData.DefinitionSpecifics,
            GetDefinitionSpecificTypes()
        );

        if (!_wiredData.DefinitionSpecifics.SequenceEqual(definitionSpecifics))
        {
            _wiredData.DefinitionSpecifics = definitionSpecifics;

            _wiredData.MarkDirty();
        }

        var typeSpecifics = NormalizeSpecifics(_wiredData.TypeSpecifics, GetTypeSpecificTypes());

        if (!_wiredData.TypeSpecifics.SequenceEqual(typeSpecifics))
        {
            _wiredData.TypeSpecifics = typeSpecifics;

            _wiredData.MarkDirty();
        }

        // A copy runs on another box's furni: what it holds is not that furni's to keep; nor is a
        // configuration a pending run holds on to.
        if (IsImported || _runsHeldConfig)
            return Task.CompletedTask;

        _wiredData.SetAction(() =>
            _ctx.RoomObject.ExtraData.UpdateSection(
                ExtraDataSectionType.WIRED,
                JsonSerializer.SerializeToNode(_wiredData, _wiredData.GetType())
            )
        );

        return Task.CompletedTask;
    }

    /// <summary>
    /// The box as its editor shows it. A picked furni that has left the room leaves the picks at
    /// once, firing or not: Habbo re-opened a box whose picked chair was picked up with the chair
    /// gone (official client capture 2026-10-24T07-44-58, 1/1).
    /// </summary>
    public WiredDataSnapshot GetSnapshot()
    {
        if (_wiredData is not null)
        {
            GetStuffIds();
            GetStuffIds2();
        }

        return _snapshot ??= BuildSnapshot();
    }

    /// <summary>
    /// Fetches what the editor shows that the box cannot read synchronously, before its editor is
    /// sent: "From Another Room" lists the variables the owner's other rooms share. True when it
    /// changed what <see cref="GetWiredContextSnapshots"/> returns.
    /// </summary>
    public virtual Task<bool> RefreshEditorContextAsync(CancellationToken ct) =>
        Task.FromResult(false);

    /// <summary>
    /// What the editor shows of whoever opens it rather than of the box: the group boxes list the
    /// groups that player owns. Added to <see cref="GetWiredContextSnapshots"/> for them alone.
    /// </summary>
    public virtual Task<List<WiredVariableContextSnapshot>> GetViewerContextSnapshotsAsync(
        PlayerId viewer,
        CancellationToken ct
    ) => Task.FromResult<List<WiredVariableContextSnapshot>>([]);

    /// <summary>Drops the cached editor snapshot, so the next read builds it again.</summary>
    public void InvalidateSnapshot() => _snapshot = null;

    /// <summary>
    /// The box's text as the editor is sent it: what was saved, unless the box writes something
    /// of its own there (the snapshot boxes, <see cref="FormatFurniSnapshot"/>).
    /// </summary>
    protected virtual string GetEditorStringParam() => _wiredData.StringParam;

    protected virtual WiredDataSnapshot BuildSnapshot() =>
        new()
        {
            WiredType = WiredType,
            FurniLimit = WiredConfig.SelectedItemsLimit,
            StuffIds = GetValidStuffIds(_wiredData.StuffIds, out var validStuffIds)
                ? WiredFurniIds.ToClient(FurniModule, validStuffIds)
                : [],
            StuffIds2 = GetValidStuffIds(_wiredData.StuffIds2, out var validStuffIds2)
                ? WiredFurniIds.ToClient(FurniModule, validStuffIds2)
                : [],
            StuffTypeId = _ctx.Definition.SpriteId,
            Id = _ctx.ObjectId,
            StringParam = GetEditorStringParam(),
            IntParams = _wiredData.IntParams,
            VariableIds = OnePerVariableSlot(
                GetValidVariableIds(
                    _wiredData.VariableIds,
                    out var validVariableIds,
                    keepRemoved: true
                )
                    ? validVariableIds
                    : []
            ),
            FurniSourceTypes = GetFurniSources(),
            PlayerSourceTypes = GetPlayerSources(),
            Code = WiredCode,
            AdvancedMode = SupportsAdvancedMode(),
            AmountFurniSelections = [],
            AllowWallFurni = MayPickWallFurni,
            AllowedFurniSources = GetAllowedFurniSources(),
            AllowedPlayerSources = GetOfferedPlayerSources(),
            DefaultFurniSources = GetDefaultFurniSources(),
            DefaultPlayerSources = GetDefaultPlayerSources(),
            DefinitionSpecifics = GetDefinitionSpecifics(),
            TypeSpecifics = GetTypeSpecifics(),
            ContextSnapshots = GetWiredContextSnapshots(),
            DefaultIntParams = GetDefaultIntParams(),
        };

    public override async Task OnAttachAsync(CancellationToken ct)
    {
        await base.OnAttachAsync(ct);

        await OnWiredStackChangedAsync(
            ActionContext.CreateForSystem(_roomGrain.RoomId),
            [_ctx.GetTileIdx()],
            ct
        );
    }

    public override async Task OnDetachAsync(CancellationToken ct)
    {
        await base.OnDetachAsync(ct);

        await OnWiredStackChangedAsync(
            ActionContext.CreateForSystem(_roomGrain.RoomId),
            [_ctx.GetTileIdx()],
            ct
        );
    }

    public override Task OnStateChangedAsync(CancellationToken ct) => Task.CompletedTask;

    public override async Task OnMoveAsync(ActionContext ctx, int prevIdx, CancellationToken ct)
    {
        await base.OnMoveAsync(ctx, prevIdx, ct);

        await OnWiredStackChangedAsync(ctx, [_ctx.GetTileIdx(), prevIdx], ct);
    }

    public override async Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        await base.OnPickupAsync(ctx, ct);

        _ctx.RoomObject.ExtraData.DeleteSection(ExtraDataSectionType.WIRED);

        if (KeepsFurniSnapshot)
            DeleteFurniSnapshot();

        await OnWiredStackChangedAsync(ctx, [_ctx.GetTileIdx()], ct);
    }

    /// <summary>
    /// Every wired box is used (its editor opened) by those with rights, whatever its furni
    /// definition says: Habbo sends wired boxes with usage Rights (recorded on hhus, WIN63-
    /// 202610121709, ObjectAdd of wf_trg_click_tile, wf_trg_click_user and wf_slc_furni_area). A
    /// definition imported with usage Nobody otherwise blocks the double-click and the editor
    /// never opens.
    /// </summary>
    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Controller;

    /// <summary>
    /// Habbo flips the box's state on every use, then opens the editor (ObjectDataUpdate before
    /// Open in the official client's capture). A player the room's wired permissions do not let
    /// modify wired gets neither: a rights holder double-clicking a box, or pressing Use, opened
    /// no editor and the owner in the room saw no state change (official client capture
    /// 2026-10-24, two accounts, wlabduo-full-20261024-155825, W3 lab trigger.24.E7, 2/2).
    /// </summary>
    public override async Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct)
    {
        if (ctx.Origin == ActionOrigin.Player && !await _roomGrain.CanModifyWiredAsync(ctx, ct))
            return;

        await FlashActivationStateAsync(ct);

        await GrainFactory.SendComposerToPlayerAsync(
            ctx.PlayerId,
            new OpenEventMessageComposer { ItemId = _ctx.ObjectId },
            ct
        );
    }

    /// <summary>
    /// Stored wired data that does not fit the box (a stale shape after a definition change) is
    /// replaced by defaults; the fault is logged so the loss is visible.
    /// </summary>
    protected void LogWiredDataFault(Exception ex) =>
        Logger.LogDebug(
            ex,
            "Wired item {ItemId} in room {RoomId} carried data its box could not read",
            _ctx.ObjectId,
            _ctx.RoomId
        );

    protected bool TryGetFloorItem(int itemId, [NotNullWhen(true)] out IRoomFloorItem? floorItem) =>
        FurniModule.TryGetFloorItem(itemId, out floorItem);

    /// <summary>Every avatar a selection picked: players, pets and bots alike.</summary>
    protected List<IRoomAvatar> GetAvatars(IWiredSelectionSet selection)
    {
        var avatars = new List<IRoomAvatar>();

        foreach (var avatarId in selection.SelectedAvatarIds)
        {
            if (AvatarModule.TryGetAvatar(avatarId, out var avatar))
                avatars.Add(avatar);
        }

        return avatars;
    }

    /// <summary>
    /// The users a selection picked, as <see cref="WiredUsers"/> counts them: players and bots. A
    /// box asking a user for what only a player has (a group, a badge) finds a bot
    /// without it rather than leaving it out: Actor In Group failed for a bot triggering (official
    /// client capture 2026-10-24, W3 lab condition.10.B2, 4/4), where an empty selection passes.
    /// </summary>
    protected List<IRoomAvatar> GetUsers(IWiredSelectionSet selection)
    {
        var users = new List<IRoomAvatar>();

        foreach (var avatar in GetAvatars(selection))
        {
            if (WiredUsers.Counts(avatar))
                users.Add(avatar);
        }

        return users;
    }

    /// <summary>
    /// Only the players a selection picked. A box that can act on a pet or a bot asks for
    /// <see cref="GetAvatars"/> instead; this one is for what a player alone can be (kicked,
    /// muted, given a badge).
    /// </summary>
    protected List<IRoomPlayer> GetPlayers(IWiredSelectionSet selection)
    {
        var players = new List<IRoomPlayer>();

        foreach (var avatar in GetAvatars(selection))
        {
            if (avatar is IRoomPlayer player)
                players.Add(player);
        }

        return players;
    }

    /// <summary>The floor items of a selection that are still in the room.</summary>
    protected List<IRoomFloorItem> GetFloorItems(IWiredSelectionSet selection)
    {
        var items = new List<IRoomFloorItem>();

        foreach (var itemId in selection.SelectedFurniIds)
        {
            if (TryGetFloorItem(itemId, out var item))
                items.Add(item);
        }

        return items;
    }

    /// <summary>The wall items of a selection that are still in the room.</summary>
    protected List<IRoomWallItem> GetWallItems(IWiredSelectionSet selection)
    {
        var items = new List<IRoomWallItem>();

        foreach (var itemId in selection.SelectedFurniIds)
        {
            if (FurniModule.TryGetItem(itemId, out var item) && item is IRoomWallItem wallItem)
                items.Add(wallItem);
        }

        return items;
    }

    /// <summary>
    /// An int param, or the default when the box has fewer params than expected.
    /// <typeparamref name="T"/> is the type the param's rule declares: an enum rule is read as
    /// its enum, never as <c>int</c> and cast. Asking for another type is a mistake in the box,
    /// not in the stored data, and is logged as one; the fallback it returns hid that for every
    /// box reading a variable target, which all ignored the target they were saved with.
    /// </summary>
    protected T GetIntParamOrDefault<T>(int index, T fallback)
    {
        try
        {
            if (_wiredData is null || index >= _wiredData.IntParams.Count)
                return fallback;

            return _wiredData.GetIntParam<T>(index);
        }
        catch (WiredParamTypeMismatchException ex)
        {
            Logger.LogError(
                ex,
                "Wired box {Logic} (item {ItemId}, room {RoomId}) reads int param {Index} as the wrong type",
                GetType().Name,
                _ctx.ObjectId,
                _ctx.RoomId,
                index
            );

            return fallback;
        }
        catch (Exception ex)
        {
            LogWiredDataFault(ex);

            return fallback;
        }
    }

    protected virtual Task OnWiredStackChangedAsync(
        ActionContext ctx,
        List<int> ids,
        CancellationToken ct
    ) =>
        _ctx.PublishRoomEventAsync(
            new RoomWiredStackChangedEvent
            {
                RoomId = _ctx.RoomId,
                CausedBy = ctx,
                StackIds = ids,
            },
            ct
        );
}

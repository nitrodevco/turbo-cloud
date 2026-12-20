using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;

namespace WiredBlueprints;

/// <summary>One furni the editor's toolbox offers: its class name, what kind of node it is and its name.</summary>
public sealed record ToolboxEntry(string Type, string Kind, string Name);

/// <summary>How many furni and user pins a box of this furni has.</summary>
public sealed record TypePins(string Type, int Furni, int Users);

/// <summary>
/// What the editor is told about the wired the hotel has: the toolbox, read from the hotel's
/// furni by Habbo's class names (<c>wf_trg_*</c>, <c>wf_act_*</c>...), and each kind of box's
/// pins, learned from the first box of that kind a room is asked about (a box's slots are its
/// logic's, the same in every room).
/// </summary>
public sealed class BlueprintCatalog(IFurnitureDefinitionProvider definitions)
{
    public const string TRIGGER = "trigger";
    public const string ACTION = "action";
    public const string CONDITION = "condition";
    public const string SELECTOR = "selector";
    public const string ADDON = "addon";
    public const string VARIABLE = "variable";
    public const string CHANNEL = "channel";

    private const int MAX_TOOLBOX = 2000;

    private static readonly (string Prefix, string Kind)[] _kinds =
    [
        ("wf_trg_", TRIGGER),
        ("wf_act_", ACTION),
        ("wf_cnd_", CONDITION),
        ("wf_slc_", SELECTOR),
        ("wf_xtra_", ADDON),
        ("wf_var_", VARIABLE),
        ("wf_antenna", CHANNEL),
    ];

    private readonly ConcurrentDictionary<string, TypePins> _pins = new(
        StringComparer.OrdinalIgnoreCase
    );

    public ImmutableArray<ToolboxEntry> Toolbox()
    {
        var entries = ImmutableArray.CreateBuilder<ToolboxEntry>();

        foreach (var name in definitions.FindNames("wf_", MAX_TOOLBOX))
        {
            if (definitions.TryGetDefinitionByName(name) is not { } definition)
                continue;

            var kind = KindOf(definition.LogicName) ?? KindOf(definition.Name);

            if (kind is not null)
                entries.Add(new ToolboxEntry(definition.Name, kind, definition.DisplayName));
        }

        return entries.ToImmutable();
    }

    /// <summary>The pins of every kind of box in <paramref name="graphs"/>, asking the room for those not known yet.</summary>
    public async Task<ImmutableArray<TypePins>> PinsAsync(
        IEnumerable<BlueprintGraph> graphs,
        IBlueprintRoom room,
        CancellationToken ct
    )
    {
        var boxes = graphs
            .SelectMany(x => x.Nodes)
            .Where(x => x.Kind == BlueprintNodeKind.Box && x.Type.Length > 0)
            .ToList();
        var unknown = boxes
            .Where(x => x.ItemId != 0 && !_pins.ContainsKey(x.Type))
            .DistinctBy(x => x.Type, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var asked = await Task.WhenAll(unknown.Select(x => room.BoxAsync(x.ItemId, ct)))
            .ConfigureAwait(false);

        for (var i = 0; i < unknown.Count; i++)
        {
            if (asked[i] is { } box)
                _pins[unknown[i].Type] = new TypePins(
                    unknown[i].Type,
                    box.AllowedFurniSources.Count,
                    box.AllowedPlayerSources.Count
                );
        }

        return
        [
            .. boxes.Select(x => _pins.GetValueOrDefault(x.Type)).OfType<TypePins>().Distinct(),
        ];
    }

    private static string? KindOf(string name)
    {
        foreach (var (prefix, kind) in _kinds)
        {
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return kind;
        }

        return null;
    }
}

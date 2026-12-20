using System.Text.Json.Nodes;
using FluentAssertions;
using Turbo.Gamedata;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Plugins.Content;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// What an import does with the furniture behaviours of an installed pack (the example pack of
/// <c>docs/examples/furniture-behaviours</c>), and what it tells the plugin content it made.
/// </summary>
public sealed partial class GamedataImportTests
{
    // The plan's case: the pack is installed first, Habbo's crafting table comes with a later
    // release, and it has to arrive working.
    [Fact]
    public async Task a_crafting_table_imported_after_its_pack_carries_its_recipes()
    {
        _fakes.RegisterLogics([.. LOGICS, "crafting"]);

        var release = Release(1, Item(Chair(xdim: 1), 40, "spa_c20_bath"));

        (await _furniture.PreviewImportAsync(release, Ct))!
            .Items.Single()
            .Logic.Should()
            .Be("crafting");

        await _furniture.ImportAsync(release, [], STAFF, Ct);

        var bath = (await DefinitionsAsync()).Single();

        bath.Logic.Should().Be("crafting");
        JsonNode.Parse(bath.ExtraData!)!["crafting"]!["recipes"]!
            .AsArray()
            .Select(x => x!["code"]!.GetValue<string>())
            .Should()
            .Equal(
                "clothing_maskcharcoal",
                "clothing_maskcitrus",
                "clothing_maskrose",
                "clothing_maskmint"
            );
    }

    // No pack has the other colours of the ice cream machine, and none is guessed from the one
    // it has: a pack lists each furni it means.
    [Fact]
    public async Task a_colour_variant_no_pack_lists_arrives_plain()
    {
        _fakes.RegisterLogics([.. LOGICS, "vending_machine"]);

        await _furniture.ImportAsync(
            Release(1, Item(Chair(xdim: 1), 40, "rare_icecream*2")),
            [],
            STAFF,
            Ct
        );

        var machine = (await DefinitionsAsync()).Single();

        machine.Logic.Should().Be("default_floor");
        machine.ExtraData.Should().BeNull();
    }

    // Content that waited for a furni is given through the furni library, which the write that
    // made the furni has to have let go of first: Arrivals takes the write lock as it is told.
    [Fact]
    public async Task every_write_that_makes_a_furni_tells_the_waiting_content_once_it_is_done()
    {
        var release = Release(
            1,
            Item(Chair(xdim: 1), 40, "fridge"),
            Item(Chair(xdim: 1), 41, "poster_stand")
        );

        await _furniture.ImportAsync(release, [], STAFF, Ct);

        _arrived.Told.Should().Equal(["furni fridge", "furni poster_stand"]);
        _arrived.Told.Clear();

        // Nothing new the second time: nobody is told.
        await _furniture.ImportAsync(
            Release(
                2,
                Item(Chair(xdim: 2), 40, "fridge"),
                Item(Chair(xdim: 2), 41, "poster_stand")
            ),
            [],
            STAFF,
            Ct
        );

        _arrived.Told.Should().BeEmpty();

        await _furniture.CreateDefinitionsAsync(
            ProductType.Floor,
            new JsonObject { ["classname"] = "my_lamp" },
            [2],
            STAFF,
            Ct
        );

        _arrived.Told.Should().Equal(["furni my_lamp", "furni my_lamp*2"]);
        _arrived.Told.Clear();

        var lamp = (await DefinitionsAsync()).Single(x => x.Name == "my_lamp");

        await _furniture.UpdateDefinitionAsync(
            lamp.Id,
            new JsonObject { ["classname"] = "my_lantern" },
            STAFF,
            Ct
        );
        await _furniture.UpdateDefinitionAsync(
            lamp.Id,
            new JsonObject { ["name"] = "Lantern" },
            STAFF,
            Ct
        );

        _arrived
            .Told.Should()
            .Equal(["furni my_lantern"], "a rename makes the furni, a new name does not");
    }

    /// <summary>What the furni library said had arrived, each time taking the write lock a furniture write holds.</summary>
    private sealed class Arrivals(GamedataWriteLock writes) : IPluginContentRetry
    {
        public List<string> Told { get; } = [];

        public async Task ArrivedAsync(IReadOnlyCollection<string> arrived, CancellationToken ct)
        {
            using var held = CancellationTokenSource.CreateLinkedTokenSource(ct);

            held.CancelAfter(TimeSpan.FromSeconds(10));
            await writes.RunAsync(
                () =>
                {
                    Told.AddRange(arrived);

                    return Task.FromResult(true);
                },
                held.Token
            );
        }
    }
}

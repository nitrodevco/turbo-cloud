using System.Text.Json;
using FluentAssertions;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Wired.Storage;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A permanent variable keeps its store in its box's extra data, saved under text keys
/// ("variable|target type|holder"). In memory the store is keyed by the key itself and builds
/// the text only when it is saved, so a store a room saved before reads back, and saves again,
/// exactly as it was.
/// </summary>
public sealed class WiredVariableStoreFormatTests
{
    private const string SAVED = """
        {"Store":{"123456789|1|5":{"Value":12},"123456789|0|40":{"Value":-3}},"Timestamps":{"123456789|1|5":{"CreatedAtMs":1000,"UpdatedAtMs":2000}}}
        """;

    private static readonly WiredVariableId VARIABLE = new(123456789);

    [Fact]
    public void A_saved_store_reads_back_by_key_and_saves_unchanged()
    {
        var store = JsonSerializer.Deserialize<KeyValueStore>(SAVED)!;
        var user = new WiredVariableKey(VARIABLE, WiredVariableTargetType.User, 5);
        var furni = new WiredVariableKey(VARIABLE, WiredVariableTargetType.Furni, 40);

        store.TryGetValue(user, out var userValue).Should().BeTrue();
        userValue.Should().Be(new WiredVariableValue(12));
        store.TryGetValue(furni, out var furniValue).Should().BeTrue();
        furniValue.Should().Be(new WiredVariableValue(-3));
        store.TryGetTimestamps(user, out var createdAt, out var updatedAt).Should().BeTrue();
        (createdAt, updatedAt).Should().Be((1000L, 2000L));

        JsonSerializer.Serialize(store).Should().Be(SAVED);
    }

    [Fact]
    public void A_saved_key_that_names_no_holder_is_dropped_and_the_rest_kept()
    {
        var store = JsonSerializer.Deserialize<KeyValueStore>(
            """{"Store":{"not a key":{"Value":1},"123456789|1|5":{"Value":2}},"Timestamps":{}}"""
        )!;

        store.Store.Should().ContainSingle();
        store
            .TryGetValue(
                new WiredVariableKey(VARIABLE, WiredVariableTargetType.User, 5),
                out var value
            )
            .Should()
            .BeTrue();
        value.Should().Be(new WiredVariableValue(2));
    }

    [Fact]
    public async Task A_value_given_now_is_saved_under_its_text_key()
    {
        var clock = new ManualTimeProvider(ManualTimeProvider.FixedStart);
        var store = new KeyValueStore { Clock = clock };
        var key = new WiredVariableKey(VARIABLE, WiredVariableTargetType.User, 7);

        (await store.GiveValueAsync(key, new WiredVariableValue(9))).Should().BeTrue();

        var saved = JsonSerializer.SerializeToElement(store);
        var stamp = clock.GetUtcNow().ToUnixTimeMilliseconds();

        saved
            .GetProperty("Store")
            .GetProperty("123456789|1|7")
            .GetProperty("Value")
            .GetInt64()
            .Should()
            .Be(9);
        saved
            .GetProperty("Timestamps")
            .GetProperty("123456789|1|7")
            .GetProperty("CreatedAtMs")
            .GetInt64()
            .Should()
            .Be(stamp);
    }
}

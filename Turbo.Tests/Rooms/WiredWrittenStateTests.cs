using FluentAssertions;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Variables.Furniture;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// What wired's Change Variable makes of a number written to a furni's <c>@state</c> (official
/// client capture 2026-12-25, qlab-ctx48). Ours showed any number it was given.
/// </summary>
public sealed class WiredWrittenStateTests
{
    private const int FURNI = 20;

    private readonly WiredRoom _room = new(6, 6);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("lamp_armas", 2, 1, 1)]
    [InlineData("lamp_armas", 2, 2, 0)]
    [InlineData("lamp_armas", 2, -1, 0)]
    [InlineData("wf_colortile", 7, 6, 6)]
    [InlineData("wf_colortile", 7, 7, 0)]
    [InlineData("wf_colortile", 7, 8, 0)]
    [InlineData("wf_colortile", 7, 1000, 0)]
    [InlineData("wf_colortile", 7, -1000, 0)]
    [InlineData("wf_antenna1", 2, 0, 1)]
    public async Task A_furni_takes_its_own_states_and_shows_its_first_for_any_other_number(
        string className,
        int states,
        int written,
        int shown
    )
    {
        var furni = _room.AddFloorItem(FURNI, 2, 2, className: className, totalStates: states);
        await furni.Logic.SetStateAsync(1);

        await WriteAsync(written);

        furni.Logic.GetState().Should().Be(shown);
    }

    [Fact]
    public async Task The_state_it_is_in_is_not_sent_again()
    {
        _room.AddFloorItem(FURNI, 2, 2, className: "lamp_armas");

        await WriteAsync(0);
        await WriteAsync(6);

        _room.Harness.Fakes.SentToRoom<ObjectDataUpdateMessageComposer>().Should().BeEmpty();
    }

    private async Task WriteAsync(int value)
    {
        var state = new FurnitureStateVariable(_room.Harness.Room);

        await state.SetValueAsync(
            new WiredExecutionContext(_room.Harness.Room) { CancellationToken = Ct },
            new WiredVariableKey(
                state.GetVarSnapshot().VariableId,
                WiredVariableTargetType.Furni,
                FURNI
            ),
            value
        );
    }
}

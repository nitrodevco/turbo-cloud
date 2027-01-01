using FluentAssertions;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Room.Action;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;
using Turbo.Rooms.Object.Avatars.Pet;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Selectors;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// "Give User Effect", its sandbox and the two "User Has Effect" as Habbo's work (official client
/// capture 2026-12-23, WIRED TEST).
/// </summary>
public sealed class WiredUserEffectBoxTests
{
    private const int USER = 5;
    private const int OTHER = 6;
    private const int BOX = 1;
    private const int TRAMPOLINE = 40;
    private const int TREADMILL = 41;
    private const int CHAIR = 42;
    private const int SMASHED_BAUBLES = 43;
    private const int MOUSE_TRAP = 44;
    private const int TRAMPOLINE_EFFECT = 193;
    private const int TREADMILL_EFFECT = 194;

    private readonly WiredStacks _stacks = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private WiredRoom Room => _stacks.Room;

    public WiredUserEffectBoxTests()
    {
        Room.Enter(USER, 1, 1);
        AddEffectFurni(TRAMPOLINE, 8, 8, "193");
        AddEffectFurni(TREADMILL, 8, 7, "194");
        AddTrap(SMASHED_BAUBLES, 8, 6, "0,3000");
        AddTrap(MOUSE_TRAP, 8, 4, "4,3000");
        Room.AddFloorItem(CHAIR, 8, 5);
    }

    [Fact]
    public void The_boxes_offer_Habbos_effects_in_its_order()
    {
        FurnitureWiredLogic[] boxes =
        [
            Room.AddBox<WiredActionGiveUserEffect>(1, 0, 0, "wf_act_give_user_effect"),
            Room.AddBox<WiredConditionUserHasEffect>(2, 0, 0, "wf_cnd_user_has_effect"),
            Room.AddBox<WiredNegativeConditionUserHasEffect>(3, 0, 0, "wf_cnd_not_user_has_effect"),
        ];

        foreach (var box in boxes)
            box.GetWiredContextSnapshots()
                .Should()
                .ContainSingle()
                .Which.Should()
                .BeOfType<WiredEffectsContextSnapshot>()
                .Which.EffectIds.Should()
                .Equal([
                    .. (int[])[0, 1, 2, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16],
                    .. (int[])[53, 64, 65, 89, 92, 162, 186, 196, 235, 3, 17, 18],
                ]);
    }

    [Theory]
    [InlineData(new[] { 1, 0 }, new int[0], null)]
    [InlineData(new[] { 0, 0 }, new int[0], null)]
    [InlineData(new[] { 5 }, new int[0], null)]
    [InlineData(new[] { 5, 0, 9 }, new int[0], null)]
    [InlineData(new int[0], new int[0], null)]
    [InlineData(new[] { 19, 0 }, new int[0], "invalid_effect")]
    [InlineData(new[] { int.MaxValue, 0 }, new int[0], "invalid_effect")]
    [InlineData(new[] { 19, 1 }, new[] { TRAMPOLINE }, null)]
    [InlineData(new[] { 0, 2 }, new[] { TRAMPOLINE }, null)]
    [InlineData(new[] { 0, 1 }, new[] { MOUSE_TRAP }, null)]
    [InlineData(new[] { 5, 0 }, new[] { CHAIR }, null)]
    [InlineData(new[] { 0, 1 }, new int[0], "require_fx_furni")]
    [InlineData(new[] { 0, 2 }, new int[0], "require_fx_furni")]
    [InlineData(new[] { 0, 1 }, new[] { CHAIR }, "require_fx_furni")]
    [InlineData(new[] { 0, 1 }, new[] { TRAMPOLINE, CHAIR }, "require_fx_furni")]
    [InlineData(new[] { 0, 1 }, new[] { SMASHED_BAUBLES }, "require_fx_furni")]
    public async Task A_save_is_taken_or_refused_as_Habbo_does(
        int[] intParams,
        int[] picks,
        string? error
    )
    {
        Room.AddBox<WiredActionGiveUserEffect>(BOX, 0, 0, "wf_act_give_user_effect");
        Room.AddBox<WiredConditionUserHasEffect>(BOX + 1, 0, 0, "wf_cnd_user_has_effect");

        var expected = error is null ? null : $"wiredfurni.error.user_effect.{error}";

        (
            await Room.SaveWithResultAsync<UpdateActionMessage>(
                BOX,
                intParams,
                picks,
                definitionSpecifics: [0]
            )
        )
            .ErrorKey.Should()
            .Be(expected);
        (await Room.SaveWithResultAsync<UpdateConditionMessage>(BOX + 1, intParams, picks))
            .ErrorKey.Should()
            .Be(expected);
    }

    [Fact]
    public async Task Picks_are_not_asked_for_when_the_furni_come_from_elsewhere()
    {
        Room.AddBox<WiredActionGiveUserEffect>(BOX, 0, 0, "wf_act_give_user_effect");

        (
            await Room.SaveAsync<UpdateActionMessage>(
                BOX,
                [0, 1],
                furniSources:
                [
                    [WiredFurniSourceType.SelectorItems],
                ],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_effect_goes_on_at_the_next_avatar_cycle_and_is_sent_once(bool sandbox)
    {
        await _stacks.AddTriggerAsync(0, 0);

        if (sandbox)
            await _stacks.AddActionAsync<WiredActionGiveUserEffectSandbox>(
                0,
                0,
                "wf_act_give_user_effect_sandbox",
                [5]
            );
        else
            await GiveAsync([5, 0]);

        await _stacks.PublishAsync(USER);
        await _stacks.Wired.ProcessWiredAsync(100_010, dormant: false, Ct);

        SentTo(USER).Should().BeEmpty();

        await _stacks.Wired.ProcessWiredAsync(100_510, dormant: false, Ct);
        await _stacks.PublishAsync(USER);
        await _stacks.Wired.ProcessWiredAsync(101_010, dormant: false, Ct);
        await _stacks.Wired.ProcessWiredAsync(101_510, dormant: false, Ct);

        SentTo(USER).Should().Equal([5], "the same effect again is not sent");
    }

    // 8 firings at a user and a bot gave them different effects 6 times.
    [Fact]
    public async Task Each_user_gets_one_of_the_furnis_effects_drawn_every_firing()
    {
        Room.Enter(OTHER, 2, 2);
        await SelectUsersAsync(WiredUserTypeFlags.Player);
        await _stacks.AddTriggerAsync(0, 0);
        await GiveAsync(
            [0, 1],
            [TRAMPOLINE, TREADMILL],
            playerSources:
            [
                [WiredPlayerSourceType.SelectorUsers],
            ]
        );

        var given = new HashSet<(int, int)>();

        for (var i = 0; i < 80; i++)
        {
            await _stacks.FireAsync(USER);
            given.Add((Room.Avatars[USER].WiredEffectId, Room.Avatars[OTHER].WiredEffectId));
        }

        given
            .Should()
            .BeEquivalentTo([
                (TRAMPOLINE_EFFECT, TRAMPOLINE_EFFECT),
                (TRAMPOLINE_EFFECT, TREADMILL_EFFECT),
                (TREADMILL_EFFECT, TRAMPOLINE_EFFECT),
                (TREADMILL_EFFECT, TREADMILL_EFFECT),
            ]);
    }

    [Fact]
    public async Task A_pet_shows_no_effect()
    {
        var pet = new RoomPetAvatar
        {
            ObjectId = OTHER,
            PetId = 1,
            OwnerId = 1,
            OwnerName = "owner",
            RoomId = 1,
            CreatedAtUtc = DateTime.UnixEpoch,
        };
        pet.SetPosition(2, 2);
        Room.Harness.State.AvatarsByObjectId[OTHER] = pet;
        Room.Map.AddAvatar(pet, false);
        await SelectUsersAsync(WiredUserTypeFlags.Pet);
        await _stacks.AddTriggerAsync(0, 0);
        await GiveAsync(
            [5, 0],
            playerSources:
            [
                [WiredPlayerSourceType.SelectorUsers],
            ]
        );

        await _stacks.FireAsync(USER);

        pet.WiredEffectId.Should().Be(0);
        SentTo(OTHER).Should().BeEmpty();
    }

    // The effect of any of the furni will do, whichever was picked first.
    [Theory]
    [InlineData(TRAMPOLINE_EFFECT, true)]
    [InlineData(TREADMILL_EFFECT, true)]
    [InlineData(5, false)]
    public async Task User_Has_Effect_passes_for_the_effect_of_any_of_its_furni(int shown, bool has)
    {
        Room.Avatars[USER].SetWiredEffect(shown);

        (await PassesAsync<WiredConditionUserHasEffect>("wf_cnd_user_has_effect")).Should().Be(has);
        (await PassesAsync<WiredNegativeConditionUserHasEffect>("wf_cnd_not_user_has_effect"))
            .Should()
            .Be(!has);
    }

    private async Task<bool> PassesAsync<TCondition>(string logic)
        where TCondition : class, IRoomObjectLogic
    {
        // A stack of its own for each condition, whose sandbox effect says whether it passed.
        var y = logic.Contains("not") ? 2 : 4;
        var id = 100 + y;

        await _stacks.AddTriggerAsync(0, y);
        Room.AddBox<TCondition>(id, 0, y, logic);
        (await Room.SaveAsync<UpdateConditionMessage>(id, [0, 1], [TREADMILL, TRAMPOLINE]))
            .Should()
            .BeTrue();
        await _stacks.AddActionAsync<WiredActionGiveUserEffectSandbox>(
            0,
            y,
            "wf_act_give_user_effect_sandbox",
            [y]
        );

        var shown = Room.Avatars[USER].WiredEffectId;
        await _stacks.FireAsync(USER);
        var passed = Room.Avatars[USER].WiredEffectId == y;
        Room.Avatars[USER].SetWiredEffect(shown);

        return passed;
    }

    private Task GiveAsync(
        int[] intParams,
        int[]? picks = null,
        WiredPlayerSourceType[][]? playerSources = null
    ) =>
        _stacks.AddActionAsync<WiredActionGiveUserEffect>(
            0,
            0,
            "wf_act_give_user_effect",
            intParams,
            stuffIds: picks,
            playerSources: playerSources
        );

    private async Task SelectUsersAsync(WiredUserTypeFlags kind)
    {
        Room.AddBox<WiredSelectorEntitiesByType>(BOX, 0, 0, "wf_slc_users_bytype");
        (await Room.SaveAsync<UpdateSelectorMessage>(BOX, [(int)kind])).Should().BeTrue();
    }

    private void AddEffectFurni(int id, int x, int y, string customParams) =>
        Room.AddFloorItem(id, x, y, customParams: customParams, createLogic: (factory, ctx) =>
            new FurnitureEffectAreaLogic(factory, ctx)
        );

    private void AddTrap(int id, int x, int y, string customParams) =>
        Room.AddFloorItem(id, x, y, customParams: customParams, createLogic: (factory, ctx) =>
            new FurnitureEffectTrapLogic(factory, ctx)
        );

    private List<int> SentTo(int objectId) =>
        [
            .. Room
                .Harness.Fakes.SentToRoom<AvatarEffectMessageComposer>()
                .Where(x => x.ObjectId == (RoomObjectId)objectId)
                .Select(x => x.EffectId),
        ];
}

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Operations;
using Turbo.Operations.Configuration;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Inventory.Snapshots;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.WiredTrading;
using Turbo.Primitives.WiredTrading.Enums;
using Turbo.Primitives.WiredTrading.Snapshots;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Operations;

/// <summary>
/// The self donation tool, as nitro-next's port of Flash's <c>roomevents/misc/SelfDonationTool</c>
/// drives it: <c>SelfDonateItem</c> carries the chosen <c>ChestItemType</c> (wall or floor, the
/// furni's definition id, a poster's id or the empty string) and an amount, and the tool shows an alert for the
/// code it is answered with - 0 given, 1 not allowed, anything else failed.
/// </summary>
public sealed class SelfDonationTests
{
    private const int PLAYER = 1;
    private const int CHAIR = 100;
    private const int POSTER = 200;
    private const int MAX = 5;

    private readonly PacketHarness _harness = new();
    private readonly List<(int DefinitionId, string? ExtraData, MovementCause Cause)> _granted = [];
    private bool _allowed = true;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Fakes Fakes => _harness.Fakes;

    public SelfDonationTests()
    {
        Fakes.Handlers["HasAsync"] = call =>
            Task.FromResult(_allowed && (string)call.Args[0]! == PermissionNodes.Command.GIVEITEM);
        Fakes.Handlers["TryGetDefinition"] = call =>
            (int)call.Args[0]! switch
            {
                CHAIR => Definition(CHAIR, ProductType.Floor, FurnitureCategory.Default),
                POSTER => Definition(POSTER, ProductType.Wall, FurnitureCategory.Poster),
                _ => null,
            };
        Fakes.Handlers["GrantFurnitureAsync"] = call =>
        {
            _granted.Add(((int)call.Args[0]!, (string?)call.Args[1], (MovementCause)call.Args[2]!));

            return Task.FromResult<FurnitureItemSnapshot?>(
                (FurnitureItemSnapshot)
                    System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(
                        typeof(FurnitureItemSnapshot)
                    )
            );
        };

        _harness.Resolver.Overrides[typeof(ISelfDonationService)] = Service();
    }

    [Fact]
    public void SelfDonateItem_reads_the_item_type_then_the_amount()
    {
        PacketHarness
            .Parse(
                PacketHarness.Incoming("SelfDonateItemMessageEvent"),
                PacketHarness.Payload(w => w.Bool(true).Int(POSTER).String("52").Int(7))
            )
            .Should()
            .Be(
                new SelfDonateItemMessage
                {
                    Type = new()
                    {
                        IsWallItem = true,
                        TypeId = POSTER,
                        LegacyPosterId = "52",
                    },
                    Amount = 7,
                }
            );
    }

    [Fact]
    public async Task A_player_who_may_give_items_is_given_the_furni_and_told_so()
    {
        var sent = await DonateAsync(Chair, 3);

        sent.Should().ContainSingle();
        sent[0].Header.Should().Be(PacketHarness.Outgoing("SelfDonationResultMessageComposer"));
        (sent[0].PopInt(), sent[0].Remaining).Should().Be(((int)SelfDonationResultType.Success, 0));

        _granted
            .Select(x => (x.DefinitionId, x.ExtraData))
            .Should()
            .Equal((CHAIR, null), (CHAIR, null), (CHAIR, null));
        _granted.Should().OnlyContain(x => x.Cause.Cause == MovementCauses.STAFF_GIVE_ITEM);
        _granted.Select(x => x.Cause.OperationId).Distinct().Should().ContainSingle();
        _granted.Select(x => (int)x.Cause.FirstSeq).Should().Equal(0, 1, 2);
    }

    [Fact]
    public async Task A_poster_is_the_one_its_type_names()
    {
        await DonateAsync(
            new()
            {
                IsWallItem = true,
                TypeId = POSTER,
                LegacyPosterId = "52",
            },
            1
        );

        _granted.Should().ContainSingle().Which.ExtraData.Should().Contain("\"52\"");
    }

    [Fact]
    public async Task A_player_without_the_permission_is_told_it_is_not_allowed()
    {
        _allowed = false;

        var sent = await DonateAsync(Chair, 1);

        sent.Should()
            .ContainSingle()
            .Which.PopInt()
            .Should()
            .Be((int)SelfDonationResultType.NotAllowed);
        _granted.Should().BeEmpty();
    }

    [Theory]
    [InlineData(CHAIR, 0)]
    [InlineData(CHAIR, -4)]
    [InlineData(CHAIR, MAX + 1)]
    [InlineData(12345, 1)]
    // A wall furni's id, asked for as a floor item.
    [InlineData(POSTER, 1)]
    public async Task An_amount_past_the_limit_or_a_type_the_hotel_lacks_gives_nothing(
        int typeId,
        int amount
    )
    {
        var sent = await DonateAsync(Chair with { TypeId = typeId }, amount);

        sent.Should()
            .ContainSingle()
            .Which.PopInt()
            .Should()
            .Be((int)SelfDonationResultType.Failed);
        _granted.Should().BeEmpty();
    }

    private static ChestItemTypeSnapshot Chair =>
        new()
        {
            IsWallItem = false,
            TypeId = CHAIR,
            LegacyPosterId = string.Empty,
        };

    private Task<List<Turbo.Primitives.Packets.ClientPacket>> DonateAsync(
        ChestItemTypeSnapshot type,
        int amount
    ) =>
        _harness.SendAsync(
            PacketHarness.Incoming("SelfDonateItemMessageEvent"),
            PacketHarness.Payload(w =>
                w.Bool(type.IsWallItem).Int(type.TypeId).String(type.LegacyPosterId).Int(amount)
            ),
            PLAYER
        );

    private SelfDonationService Service() =>
        new(
            Fakes.Create<IGrainFactory>(),
            Fakes.Create<IFurnitureDefinitionProvider>(),
            Options.Create(new OperationsConfig { MaxGiveItemCount = MAX }),
            NullLogger<SelfDonationService>.Instance
        );

    private static FurnitureDefinitionSnapshot Definition(
        int id,
        ProductType type,
        FurnitureCategory category
    )
    {
        var definition = (FurnitureDefinitionSnapshot)
            System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(
                typeof(FurnitureDefinitionSnapshot)
            );

        return definition with
        {
            Id = id,
            Name = $"furni_{id}",
            ProductType = type,
            FurniCategory = category,
        };
    }
}

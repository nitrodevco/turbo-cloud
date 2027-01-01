using FluentAssertions;
using Orleans;
using Turbo.Database.Entities.Players;
using Turbo.Players.Grains.Settings;
using Turbo.Primitives.Messages.Outgoing.Nft;
using Turbo.Primitives.Messages.Outgoing.Room.Chat;
using Turbo.Primitives.Navigator.Enums;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Grains.Settings;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Players;

/// <summary>
/// A chat style given or taken while the player is online. The client keeps the purchasable
/// styles it was told of on room entry (ids 10000 to 99999) and changes that list one style at a
/// time from <c>UserPurchasableChatStyleChanged</c> (<c>added:bool, styleId:int</c>); the NFT
/// styles (1000 to 9999) have no such message, so their list is sent whole. Nothing granted one
/// during play, so a new style showed only after the player's settings were loaded again.
/// </summary>
public sealed class ChatStyleGrantTests : IDisposable
{
    private const int PLAYER = 1;
    private const int PLAIN = 5;
    private const int NFT = 1500;
    private const int PURCHASABLE = 10001;
    private const int PURCHASABLE_LOW = 60;

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ChatStyleGrantTests()
    {
        _db.Insert(
            new PlayerEntity
            {
                Id = PLAYER,
                Name = "player",
                Figure = "hd-180-1",
                Gender = AvatarGenderType.Male,
                PlayerStatus = PlayerStatusType.Offline,
            }
        );
        _db.Insert(new PlayerChatStyleEntity { Id = 1, ClientStyleId = PLAIN });
        _db.Insert(new PlayerChatStyleEntity { Id = 2, ClientStyleId = NFT });
        _db.Insert(
            new PlayerChatStyleEntity
            {
                Id = 3,
                ClientStyleId = PURCHASABLE,
                Purchasable = true,
            }
        );
        _db.Insert(
            new PlayerChatStyleEntity
            {
                Id = 4,
                ClientStyleId = PURCHASABLE_LOW,
                Purchasable = true,
            }
        );
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task A_purchasable_style_given_is_owned_kept_and_told_to_the_client()
    {
        var settings = await SettingsAsync();

        (await settings.GrantChatStyleAsync(PURCHASABLE, Ct)).Should().BeTrue();

        (await settings.OwnsChatStyleAsync(PURCHASABLE, Ct)).Should().BeTrue();
        Sent()
            .Should()
            .Equal(
                new UserPurchasableChatStyleChangedMessageComposer
                {
                    Added = true,
                    ChatStyleId = PURCHASABLE,
                }
            );

        // Written through: a grain loaded again still has it.
        (await (await SettingsAsync()).GetOwnedPurchasableChatStyleIdsAsync(Ct))
            .Should()
            .Equal(PURCHASABLE);
    }

    /// <summary>A hotel's own owners only bubble has any id: the client was told of none under 10000.</summary>
    [Fact]
    public async Task A_style_for_owners_only_is_told_to_the_client_whatever_its_id()
    {
        var settings = await SettingsAsync();

        (await settings.GrantChatStyleAsync(PURCHASABLE_LOW, Ct)).Should().BeTrue();

        Sent()
            .Should()
            .Equal(
                new UserPurchasableChatStyleChangedMessageComposer
                {
                    Added = true,
                    ChatStyleId = PURCHASABLE_LOW,
                }
            );
        (await settings.GetOwnedPurchasableChatStyleIdsAsync(Ct)).Should().Equal(PURCHASABLE_LOW);
        (await settings.GetOwnedNftChatStyleIdsAsync(Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task A_style_is_given_once_and_only_one_a_player_can_own()
    {
        var settings = await SettingsAsync();

        (await settings.GrantChatStyleAsync(PURCHASABLE, Ct)).Should().BeTrue();
        (await settings.GrantChatStyleAsync(PURCHASABLE, Ct)).Should().BeFalse("it is owned");
        (await settings.GrantChatStyleAsync(PLAIN, Ct)).Should().BeFalse("it is everyone's");
        (await settings.GrantChatStyleAsync(424242, Ct)).Should().BeFalse("no such style");

        Sent().Should().ContainSingle();
    }

    [Fact]
    public async Task A_style_taken_is_gone_and_a_player_speaking_with_it_gets_the_plain_bubble()
    {
        var settings = await SettingsAsync();

        await settings.GrantChatStyleAsync(PURCHASABLE, Ct);
        await settings.SetChatStyleAsync(PURCHASABLE, ChatSizeType.Zero, Ct);

        (await settings.RevokeChatStyleAsync(PURCHASABLE, Ct)).Should().BeTrue();
        (await settings.RevokeChatStyleAsync(PURCHASABLE, Ct)).Should().BeFalse();

        (await settings.OwnsChatStyleAsync(PURCHASABLE, Ct)).Should().BeFalse();
        (await settings.GetSettingsAsync(Ct)).ChatStyleId.Should().Be(0);
        Sent()
            .Last()
            .Should()
            .Be(
                new UserPurchasableChatStyleChangedMessageComposer
                {
                    Added = false,
                    ChatStyleId = PURCHASABLE,
                }
            );
        (await (await SettingsAsync()).GetOwnedPurchasableChatStyleIdsAsync(Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task An_nft_style_given_sends_the_whole_nft_list()
    {
        var settings = await SettingsAsync();

        (await settings.GrantChatStyleAsync(NFT, Ct)).Should().BeTrue();

        Sent()
            .Should()
            .ContainSingle()
            .Which.Should()
            .BeOfType<UserNftChatStylesMessageComposer>()
            .Which.ChatStyleIds.Should()
            .Equal(NFT);
    }

    [Fact]
    public void The_change_is_written_as_the_client_reads_it()
    {
        var packet = PacketHarness.Encode(
            new UserPurchasableChatStyleChangedMessageComposer
            {
                Added = true,
                ChatStyleId = PURCHASABLE,
            }
        );

        packet
            .Header.Should()
            .Be(PacketHarness.Outgoing("UserPurchasableChatStyleChangedMessageComposer"));
        (packet.PopBoolean(), packet.PopInt(), packet.Remaining)
            .Should()
            .Be((true, PURCHASABLE, 0));
    }

    private List<IComposer> Sent() =>
        [.. _fakes.Log.Of("SendComposerAsync").Select(x => x.Args[0]).OfType<IComposer>()];

    private async Task<IPlayerSettingsGrain> SettingsAsync()
    {
        var grain = GrainHarness.Create<PlayerSettingsGrain>(_fakes, _db, PLAYER);
        await ((Grain)grain).OnActivateAsync(Ct);

        return (IPlayerSettingsGrain)grain;
    }
}

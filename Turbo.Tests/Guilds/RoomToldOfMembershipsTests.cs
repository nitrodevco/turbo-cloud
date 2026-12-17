using System.Collections.Immutable;
using FluentAssertions;
using Turbo.Database.Entities.Guilds;
using Turbo.Guilds.Grains;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Players.Grains.Guilds;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Guilds;

/// <summary>
/// The room a player stands in hears which groups they are in as they join or leave one, whether
/// or not they wear its badge: a group gate there asks it of their next step.
/// </summary>
public sealed class RoomToldOfMembershipsTests
{
    private const int PLAYER = 102;
    private const int GROUP = 901;
    private const int JOINED = 902;
    private const int ROOM = 7;

    private readonly InMemoryDb _db = new();
    private readonly Fakes _fakes = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Joining_a_group_not_worn_tells_the_room_every_group_they_are_in()
    {
        var grain = await MemberOfAGroupAsync();
        await AddMembershipAsync(JOINED, GuildMemberRank.Member);

        await grain.OnMembershipsChangedAsync(Ct);

        Told().Should().BeEquivalentTo([GuildId.Parse(GROUP), GuildId.Parse(JOINED)]);
        _fakes.Log.Of("SetPlayerFavouriteGuildAsync").Should().BeEmpty();
    }

    [Fact]
    public async Task Leaving_a_group_tells_the_room_they_are_out_of_it()
    {
        var grain = await MemberOfAGroupAsync();

        await using (var dbCtx = await _db.CreateDbContextAsync(Ct))
        {
            dbCtx.GuildMembers.RemoveRange(dbCtx.GuildMembers);
            await dbCtx.SaveChangesAsync(Ct);
        }

        await grain.OnMembershipsChangedAsync(Ct);

        Told().Should().BeEmpty();
    }

    // A rank given or taken, or a request still waiting, makes nobody a member or not one.
    [Fact]
    public async Task A_change_that_makes_them_no_member_tells_the_room_nothing()
    {
        var grain = await MemberOfAGroupAsync();
        await AddMembershipAsync(JOINED, GuildMemberRank.Requested);

        await grain.OnMembershipsChangedAsync(Ct);

        _fakes.Log.Of("SetPlayerGuildMembershipsAsync").Should().BeEmpty();
    }

    [Fact]
    public async Task A_player_in_no_room_has_none_to_tell()
    {
        var grain = await MemberOfAGroupAsync(inRoom: false);
        await AddMembershipAsync(JOINED, GuildMemberRank.Member);

        await grain.OnMembershipsChangedAsync(Ct);

        _fakes.Log.Of("SetPlayerGuildMembershipsAsync").Should().BeEmpty();
    }

    private ImmutableArray<GuildId> Told() =>
        _fakes
            .Log.Of("SetPlayerGuildMembershipsAsync")
            .Should()
            .ContainSingle()
            .Which.Args[1]
            .Should()
            .BeOfType<ImmutableArray<GuildId>>()
            .Subject;

    private async Task<IPlayerGuildGrain> MemberOfAGroupAsync(bool inRoom = true)
    {
        await AddMembershipAsync(GROUP, GuildMemberRank.Member);

        _fakes.Handlers["GetActiveRoomAsync"] = _ =>
            Task.FromResult(
                new RoomPointerSnapshot
                {
                    RoomId = inRoom ? ROOM : -1,
                    ActiveSinceUtc = DateTime.UtcNow,
                }
            );

        var grain = GrainHarness.Create<PlayerGuildGrain>(_fakes, _db, PLAYER);
        await ((Orleans.Grain)grain).OnActivateAsync(Ct);

        return (IPlayerGuildGrain)grain;
    }

    private async Task AddMembershipAsync(int guildId, GuildMemberRank rank)
    {
        await using var dbCtx = await _db.CreateDbContextAsync(Ct);

        dbCtx.GuildMembers.Add(
            new GuildMemberEntity
            {
                GuildEntityId = guildId,
                PlayerEntityId = PLAYER,
                Rank = rank,
                IsFavourite = false,
            }
        );
        await dbCtx.SaveChangesAsync(Ct);
    }
}

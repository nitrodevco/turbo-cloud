using FluentAssertions;
using Turbo.Database.Entities.Permissions;
using Turbo.Database.Entities.Players;
using Turbo.Players.Grains.Permissions;
using Turbo.Players.Permissions;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Players.Permissions;

/// <summary>
/// Who a node is given to, as the panel's permission search and <c>perm search</c> list it, over
/// the groups a hotel starts with: <c>admin</c> holds <c>*</c>, <c>moderator</c> <c>room.*</c>.
/// </summary>
public sealed class PermissionNodeHolderTests : IDisposable
{
    private const int NAMED = 1;
    private const int WILDCARD = 2;

    private readonly SqliteDb _db = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task An_explicit_only_node_lists_only_who_is_given_it_by_name()
    {
        var directory = await DirectoryAsync();

        (await HoldersAsync(directory, PermissionNodes.Permissions.SUPERUSER))
            .Should()
            .Equal(
                (PermissionAuditTargetType.Player, NAMED, PermissionNodes.Permissions.SUPERUSER)
            );
    }

    [Fact]
    public async Task No_wildcard_is_listed_for_a_membership_node()
    {
        var directory = await DirectoryAsync();

        (await HoldersAsync(directory, PermissionGroupNames.ToNode("admin"))).Should().BeEmpty();
    }

    [Fact]
    public async Task Any_other_node_lists_the_wildcards_over_it()
    {
        var directory = await DirectoryAsync();
        var holders = await HoldersAsync(directory, PermissionNodes.Room.ENTER_LOCKED);

        holders
            .Where(x => x.Type == PermissionAuditTargetType.Group)
            .Select(x => x.Node)
            .Should()
            .Contain(["*", "room.*"]);
        holders.Should().Contain((PermissionAuditTargetType.Player, WILDCARD, "*"));
    }

    private static async Task<
        List<(PermissionAuditTargetType Type, int Id, string Node)>
    > HoldersAsync(PermissionGroupDirectoryGrain directory, string node) =>
        [
            .. (await directory.FindNodeHoldersAsync(node, 50, Ct)).Select(x =>
                (x.TargetType, x.TargetId, x.Assignment.Node)
            ),
        ];

    private async Task<PermissionGroupDirectoryGrain> DirectoryAsync()
    {
        await SqlFiles.RunAsync(_db, "fresh-start/permissions.sql", Ct);

        AddPlayer(NAMED, PermissionNodes.Permissions.SUPERUSER);
        AddPlayer(WILDCARD, "*", "permissions.*", "group.*");

        var directory = GrainHarness.Create<PermissionGroupDirectoryGrain>(new Fakes(), _db);
        GrainHarness.Replace<IPermissionRegistryProvider>(
            directory,
            new PermissionRegistryProvider()
        );

        await directory.ReloadAsync(Ct);

        return directory;
    }

    private void AddPlayer(int id, params string[] nodes)
    {
        _db.Insert(
            new PlayerEntity
            {
                Id = id,
                Name = $"player-{id}",
                Figure = "hd-180-1",
                Gender = AvatarGenderType.Male,
                PlayerStatus = PlayerStatusType.Offline,
                CreatedAt = DateTime.UtcNow,
            }
        );

        foreach (var (index, node) in nodes.Index())
            _db.Insert(
                new PlayerPermissionNodeEntity
                {
                    Id = (id * 100) + index,
                    PlayerEntityId = id,
                    Node = node,
                    Value = true,
                }
            );
    }
}

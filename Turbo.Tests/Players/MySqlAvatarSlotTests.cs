using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Database.Entities.Players;
using Turbo.Players.Accounts;
using Turbo.Players.Configuration;
using Turbo.Primitives.Players.Accounts;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Players;

/// <summary>
/// An account's last slots asked for many times at once on a real server, where the lock on its
/// first player's row decides: as many avatars are made as there were slots. Skipped unless
/// TURBO_TEST_MYSQL is set.
/// </summary>
public sealed class MySqlAvatarSlotTests
{
    private const int ALICE = 1;
    private const int MAX = 3;

    [Fact]
    public async Task Avatars_made_at_once_never_pass_the_accounts_limit()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = await MySqlDb.CreateAsync(ct);

        await using (var seed = await db.CreateDbContextAsync(ct))
        {
            seed.Players.Add(
                new PlayerEntity
                {
                    Id = ALICE,
                    Name = "Alice",
                    Figure = "hd-180-1",
                    Gender = AvatarGenderType.Male,
                    PlayerStatus = PlayerStatusType.Offline,
                }
            );
            await seed.SaveChangesAsync(ct);
        }

        var accounts = new PlayerAccountService(
            db,
            new PassThroughWordFilter(),
            Options.Create(new OnboardingConfig()),
            Options.Create(new PlayerConfig()),
            new PlayerNamePolicy(Options.Create(new PlayerConfig())),
            NullLogger<IPlayerAccountService>.Instance
        );

        var made = await Task.WhenAll(
            Enumerable
                .Range(0, 12)
                .Select(i =>
                    Task.Run(
                        () =>
                            accounts.CreateAsync(
                                new NewPlayer($"Alice{i}", null, AvatarGenderType.Male, null)
                                {
                                    Account = new AvatarAccount(ALICE, MAX),
                                },
                                ct
                            ),
                        ct
                    )
                )
        );

        made.Count(x => x.Created is not null).Should().Be(MAX - 1);
        made.Where(x => x.Created is null)
            .Should()
            .OnlyContain(x => x.Refusal == NewPlayerRefusal.AccountFull);

        await using var check = await db.CreateDbContextAsync(ct);

        (await check.Players.CountAsync(ct)).Should().Be(MAX);
    }
}

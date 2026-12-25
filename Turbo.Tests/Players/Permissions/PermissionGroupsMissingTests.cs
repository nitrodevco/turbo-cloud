using FluentAssertions;
using Microsoft.Extensions.Logging;
using Turbo.Players.Grains.Permissions;
using Turbo.Primitives.Players.Grains.Permissions;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Players.Permissions;

/// <summary>
/// The migrations make no permission groups: a hotel started without
/// <c>scripts/sql/fresh-start/permissions.sql</c> has none, and its players could not even talk, with
/// nothing saying why.
/// </summary>
public sealed class PermissionGroupsMissingTests : IDisposable
{
    private readonly SqliteDb _db = new();
    private readonly CapturingLogger<IPermissionGroupDirectoryGrain> _log = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task A_hotel_without_the_default_group_is_told_where_its_groups_come_from()
    {
        var directory = GrainHarness.Create<PermissionGroupDirectoryGrain>(new Fakes(), _db);
        GrainHarness.Replace<ILogger<IPermissionGroupDirectoryGrain>>(directory, _log);

        await directory.ReloadAsync(Ct);

        Warnings().Should().ContainSingle().Which.Should().Contain("fresh-start/permissions.sql");

        await SqlFiles.RunAsync(_db, "fresh-start/permissions.sql", Ct);
        await directory.ReloadAsync(Ct);

        Warnings().Should().ContainSingle("the groups are there now");
    }

    private List<string> Warnings() => [.. _log.AtLeast(LogLevel.Warning).Select(x => x.Message)];
}

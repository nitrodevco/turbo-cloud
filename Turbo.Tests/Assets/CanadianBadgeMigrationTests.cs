using FluentAssertions;
using Microsoft.Data.Sqlite;
using Turbo.Database.Migrations;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Assets;

/// <summary>The records a sync kept of the Canadian hotel's badges go; every other one stays.</summary>
public sealed class CanadianBadgeMigrationTests
{
    [Fact]
    public void Only_the_canadian_badges_taken_from_habbo_are_removed()
    {
        const int BADGE = (int)AssetBundleKind.Badge;
        const int HABBO = (int)AssetBundleSource.Habbo;

        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        DataMigrations.Exec(
            connection,
            "CREATE TABLE asset_bundles (kind INT, source INT, name TEXT);"
                + "INSERT INTO asset_bundles VALUES "
                + $"({BADGE}, {HABBO}, 'ACH_Login1_HHCA.gif'), ({BADGE}, {HABBO}, 'CA1_HHCA.gif'), "
                + $"({BADGE}, {HABBO}, 'ACH_Login1.gif'), ({BADGE}, {HABBO}, 'XHHCA.gif'), "
                + $"({BADGE}, {(int)AssetBundleSource.Upload}, 'OWN_HHCA.gif'), "
                + $"({(int)AssetBundleKind.CatalogImage}, {HABBO}, 'page_HHCA.gif');"
        );

        DataMigrations.Run(connection, new RemoveCanadianBadgeBundles(), up: true);

        DataMigrations
            .Column(connection, "SELECT name FROM asset_bundles ORDER BY name")
            .Should()
            .Equal("ACH_Login1.gif", "OWN_HHCA.gif", "XHHCA.gif", "page_HHCA.gif");
    }
}

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Turbo.Database.Context;

#nullable disable

namespace Turbo.Database.Migrations;

/// <summary>
/// Gives the stock achievement resolution furni (the New Year's Resolution and Lunar Challenge
/// statues) the <c>achievement_resolution</c> logic by definition name, so a click on one opens
/// its windows. Only a definition still on the default logic is changed, so staff choices stand.
/// Data only: the model is unchanged, so there is no designer snapshot.
/// </summary>
[DbContext(typeof(TurboDbContext))]
[Migration("20261217080000_MapAchievementResolutionLogic")]
public partial class MapAchievementResolutionLogic : Migration
{
    private const string DEFAULT_LOGIC = "default_floor";
    private const string ACHIEVEMENT_RESOLUTION = "achievement_resolution";

    private const string NAMED =
        "`name` IN ('ny2013_res', 'ny2013_extrares', 'ach_resolution_test', 'china_c24_resolution1', 'china_c24_resolution2')";

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql(
            $"UPDATE `furniture_definitions` SET `logic` = '{ACHIEVEMENT_RESOLUTION}' WHERE {NAMED} AND `logic` = '{DEFAULT_LOGIC}';"
        );

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql(
            $"UPDATE `furniture_definitions` SET `logic` = '{DEFAULT_LOGIC}' WHERE {NAMED} AND `logic` = '{ACHIEVEMENT_RESOLUTION}';"
        );
}

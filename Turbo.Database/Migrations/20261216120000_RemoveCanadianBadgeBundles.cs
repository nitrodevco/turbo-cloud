using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Turbo.Database.Context;

#nullable disable

namespace Turbo.Database.Migrations
{
    /// <summary>
    /// Removes the records of the Canadian hotel's badges (<c>&lt;code&gt;_HHCA.gif</c>) that a
    /// sync took from Habbo, with a picture or without: the sync no longer lists them. One staff
    /// uploaded is kept, and so is every picture in the asset folder.
    /// <para>
    /// Down does nothing: a sync of the version before lists them again. Data only: the model is
    /// unchanged, so there is no designer snapshot.
    /// </para>
    /// </summary>
    [DbContext(typeof(TurboDbContext))]
    [Migration("20261216120000_RemoveCanadianBadgeBundles")]
    public partial class RemoveCanadianBadgeBundles : Migration
    {
        // AssetBundleKind.Badge and AssetBundleSource.Habbo as they are stored.
        private const int BADGE = 8;
        private const int HABBO = 0;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // SUBSTR rather than LIKE, where the _ would match any character.
            migrationBuilder.Sql(
                $"DELETE FROM `asset_bundles` WHERE `kind` = {BADGE} AND `source` = {HABBO} AND UPPER(SUBSTR(`name`, -9)) = '_HHCA.GIF';"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) { }
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turbo.Database.Migrations
{
    /// <summary>
    /// Client build 116's private marketplace: an offer may be made to one player
    /// (<c>marketplace_offers.recipient_player_id</c>, null for every offer there is, so each stays
    /// public), with an index for the offers made to a player.
    /// </summary>
    public partial class AddPrivateMarketplaceOffers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "recipient_player_id",
                table: "marketplace_offers",
                type: "int",
                nullable: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_marketplace_offers_recipient_player_id_state",
                table: "marketplace_offers",
                columns: new[] { "recipient_player_id", "state" }
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_marketplace_offers_recipient_player_id_state",
                table: "marketplace_offers"
            );

            migrationBuilder.DropColumn(name: "recipient_player_id", table: "marketplace_offers");
        }
    }
}

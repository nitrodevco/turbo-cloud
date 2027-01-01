using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turbo.Database.Migrations;

/// <inheritdoc />
public partial class AddClientReleases : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder
            .AddColumn<string>(
                name: "key_pair",
                table: "packet_manifests",
                type: "text",
                maxLength: 512,
                nullable: true
            )
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder
            .CreateTable(
                name: "client_publish_targets",
                columns: table => new
                {
                    id = table
                        .Column<int>(type: "int", nullable: false)
                        .Annotation(
                            "MySql:ValueGenerationStrategy",
                            MySqlValueGenerationStrategy.IdentityColumn
                        ),
                    published_at = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    revision = table
                        .Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    created_at = table
                        .Column<DateTime>(type: "datetime(6)", nullable: false)
                        .Annotation(
                            "MySql:ValueGenerationStrategy",
                            MySqlValueGenerationStrategy.IdentityColumn
                        ),
                    name = table
                        .Column<string>(type: "varchar(64)", maxLength: 64, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    protocol = table.Column<int>(type: "int", nullable: false),
                    host = table
                        .Column<string>(type: "varchar(255)", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    port = table.Column<int>(type: "int", nullable: false),
                    user = table
                        .Column<string>(type: "varchar(128)", maxLength: 128, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    password = table.Column<byte[]>(type: "longblob", nullable: true),
                    remote_path = table
                        .Column<string>(type: "varchar(512)", maxLength: 512, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    public_url = table
                        .Column<string>(type: "varchar(512)", maxLength: 512, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    allow_self_signed = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    host_key = table
                        .Column<string>(type: "varchar(512)", maxLength: 512, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    cloudflare_zone_id = table
                        .Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    cloudflare_token = table.Column<byte[]>(type: "longblob", nullable: true),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_client_publish_targets", x => x.id);
                }
            )
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder
            .CreateTable(
                name: "client_releases",
                columns: table => new
                {
                    id = table
                        .Column<int>(type: "int", nullable: false)
                        .Annotation(
                            "MySql:ValueGenerationStrategy",
                            MySqlValueGenerationStrategy.IdentityColumn
                        ),
                    build = table
                        .Column<string>(type: "varchar(128)", maxLength: 128, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    source = table.Column<int>(type: "int", nullable: false),
                    size = table.Column<long>(type: "bigint", nullable: false),
                    player_id = table.Column<int>(type: "int", nullable: false),
                    live = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    published_at = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    revision = table
                        .Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    encrypted = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    created_at = table
                        .Column<DateTime>(type: "datetime(6)", nullable: false)
                        .Annotation(
                            "MySql:ValueGenerationStrategy",
                            MySqlValueGenerationStrategy.IdentityColumn
                        ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_client_releases", x => x.id);
                }
            )
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder
            .CreateTable(
                name: "client_published_files",
                columns: table => new
                {
                    id = table
                        .Column<int>(type: "int", nullable: false)
                        .Annotation(
                            "MySql:ValueGenerationStrategy",
                            MySqlValueGenerationStrategy.IdentityColumn
                        ),
                    target_id = table.Column<int>(type: "int", nullable: false),
                    path = table
                        .Column<string>(type: "varchar(255)", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    hash = table
                        .Column<string>(type: "varchar(40)", maxLength: 40, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    unused_since = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    created_at = table
                        .Column<DateTime>(type: "datetime(6)", nullable: false)
                        .Annotation(
                            "MySql:ValueGenerationStrategy",
                            MySqlValueGenerationStrategy.IdentityColumn
                        ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_client_published_files", x => x.id);
                    table.ForeignKey(
                        name: "FK_client_published_files_client_publish_targets_target_id",
                        column: x => x.target_id,
                        principalTable: "client_publish_targets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            )
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_client_published_files_target_id_path",
            table: "client_published_files",
            columns: new[] { "target_id", "path" },
            unique: true
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "client_published_files");

        migrationBuilder.DropTable(name: "client_releases");

        migrationBuilder.DropTable(name: "client_publish_targets");

        migrationBuilder.DropColumn(name: "key_pair", table: "packet_manifests");
    }
}

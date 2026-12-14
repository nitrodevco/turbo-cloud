using System.IO;
using FluentAssertions;
using Turbo.Database.Backups;
using Xunit;

namespace Turbo.Tests.Database;

/// <summary>
/// Reading rows back out of SQL backups without running them: the rows a backup, mysqldump or
/// phpMyAdmin wrote for the tables asked for, under their columns, with text unescaped as the
/// server that wrote it escapes it; every other statement skipped; a row that can't be matched to
/// its columns refused, naming its line.
/// </summary>
public sealed class DatabaseDumpReaderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IReadOnlyDictionary<string, DatabaseDumpTable> Read(
        string sql,
        params string[] tables
    ) => DatabaseDumpReader.Read(new StringReader(sql), tables, Ct);

    [Fact]
    public void A_backups_rows_are_read_under_the_columns_its_inserts_name()
    {
        var tables = Read(
            """
            -- Turbo database backup
            SET NAMES utf8mb4;
            SET FOREIGN_KEY_CHECKS=0;
            DROP TABLE IF EXISTS `pages`;
            CREATE TABLE `pages` (
              `id` int NOT NULL AUTO_INCREMENT,
              `name` varchar(64) NOT NULL,
              PRIMARY KEY (`id`)
            ) ENGINE=InnoDB;
            INSERT INTO `pages` (`id`, `name`, `icon`, `data`) VALUES
            (1,'It''s \\back\nslashed',-3,X'CAFE'),
            (2,'',1.5e-3,NULL);
            """,
            "pages"
        );

        var rows = tables["PAGES"].Rows;

        rows.Should().HaveCount(2);
        rows[0]["id"].Should().Be("1");
        rows[0]["NAME"].Should().Be("It's \\back\nslashed");
        rows[0]["icon"].Should().Be("-3");
        rows[0]["data"].Should().BeEquivalentTo(new byte[] { 0xca, 0xfe });
        rows[1]["name"].Should().Be("");
        rows[1]["icon"].Should().Be("1.5e-3");
        rows[1]["data"].Should().BeNull();
    }

    [Fact]
    public void An_insert_naming_no_columns_takes_them_from_the_table_the_file_creates()
    {
        var tables = Read(
            """
            /*!40101 SET @OLD_CHARACTER_SET_CLIENT=@@CHARACTER_SET_CLIENT */;
            DROP TABLE IF EXISTS `catalog_pages`;
            /*!40101 SET character_set_client = utf8 */;
            CREATE TABLE `catalog_pages` (
              `id` int(11) NOT NULL AUTO_INCREMENT,
              `parent_id` int(11) DEFAULT NULL,
              `caption` varchar(128) NOT NULL DEFAULT 'a, b (c)',
              `visible` enum('0','1') NOT NULL DEFAULT '1',
              PRIMARY KEY (`id`),
              KEY `parent` (`parent_id`),
              CONSTRAINT `fk` FOREIGN KEY (`parent_id`) REFERENCES `catalog_pages` (`id`)
            ) ENGINE=InnoDB AUTO_INCREMENT=3 DEFAULT CHARSET=utf8mb4;
            LOCK TABLES `catalog_pages` WRITE;
            /*!40000 ALTER TABLE `catalog_pages` DISABLE KEYS */;
            INSERT INTO `catalog_pages` VALUES (1,NULL,'Root','1'),(2,1,'Don\'t \"quote\"',_binary '0');
            /*!40000 ALTER TABLE `catalog_pages` ENABLE KEYS */;
            UNLOCK TABLES;
            """,
            "catalog_pages"
        );

        var rows = tables["catalog_pages"].Rows;

        rows.Should().HaveCount(2);
        rows[0].Keys.Should().BeEquivalentTo("id", "parent_id", "caption", "visible");
        rows[0]["parent_id"].Should().BeNull();
        rows[1]["parent_id"].Should().Be("1");
        rows[1]["caption"].Should().Be("Don't \"quote\"");
        rows[1]["visible"].Should().Be("0");
    }

    [Fact]
    public void A_table_created_and_left_empty_is_there_with_no_rows_and_one_not_in_the_file_is_not()
    {
        var tables = Read(
            """
            CREATE TABLE `offers` (`id` int, `page_id` int);
            CREATE TABLE IF NOT EXISTS `players` (`id` int);
            INSERT INTO `players` VALUES (1);
            """,
            "offers",
            "products"
        );

        tables.Keys.Should().Equal("offers");
        tables["offers"].Rows.Should().BeEmpty();
    }

    [Fact]
    public void Other_tables_inserts_are_skipped_whatever_they_hold()
    {
        var tables = Read(
            """
            INSERT INTO `players` (`id`, `motto`) VALUES (1, 'a ; b'), (2, (SELECT 1));
            INSERT INTO hotel.`pages` (`id`) VALUES (5) ON DUPLICATE KEY UPDATE `id` = VALUES(`id`);
            INSERT INTO players SET id = 6;
            INSERT INTO `pages_old` (`id`) VALUES (7);
            """,
            "pages"
        );

        tables["pages"].Rows.Should().ContainSingle().Which["id"].Should().Be("5");
    }

    [Fact]
    public void After_SQLites_pragma_a_backslash_is_text()
    {
        var tables = Read(
            """
            PRAGMA foreign_keys = OFF;
            CREATE TABLE "pages" ("id" INTEGER NOT NULL, "name" TEXT);
            INSERT INTO "pages" ("id", "name") VALUES
            (1,'C:\path\n ''quoted''');
            """,
            "pages"
        );

        tables["pages"].Rows.Single()["name"].Should().Be("C:\\path\\n 'quoted'");
    }

    [Fact]
    public void A_row_with_more_values_than_columns_is_refused_naming_its_line()
    {
        var read = () =>
            Read(
                """
                INSERT INTO `pages` (`id`, `name`) VALUES
                (1,'one'),
                (2,'two','three');
                """,
                "pages"
            );

        read.Should()
            .Throw<InvalidDataException>()
            .WithMessage("Line 3: a row of pages has 3 values for 2 columns.");
    }

    [Fact]
    public void An_insert_with_no_columns_into_a_table_the_file_does_not_create_is_refused()
    {
        var read = () => Read("INSERT INTO `pages` VALUES (1,'one');", "pages");

        read.Should().Throw<InvalidDataException>().WithMessage("*names no columns*");
    }

    [Fact]
    public void A_value_that_is_not_written_out_is_refused()
    {
        var read = () => Read("INSERT INTO `pages` (`id`) VALUES (NOW());", "pages");

        read.Should().Throw<InvalidDataException>().WithMessage("Line 1: *\"NOW\"*");
    }

    [Fact]
    public void A_quote_left_open_is_refused()
    {
        var read = () => Read("INSERT INTO `pages` (`id`) VALUES\n('one);", "pages");

        read.Should()
            .Throw<InvalidDataException>()
            .WithMessage("Line 2: a quote opened here is never closed.");
    }
}

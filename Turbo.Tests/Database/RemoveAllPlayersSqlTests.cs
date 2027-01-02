using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Turbo.Database.Context;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Database;

/// <summary>
/// That <c>scripts/sql/remove-all-players.sql</c> knows every table of the model that holds something
/// of a player's. It empties them with the foreign keys off and the ids start over, so a table it
/// misses gives its old rows to whoever gets the id next. <see cref="MySqlRemoveAllPlayersTests"/>
/// runs it.
/// </summary>
public sealed partial class RemoveAllPlayersSqlTests : IDisposable
{
    /// <summary>
    /// The hotel's setup that names a player: the table, and the column the script takes them out of.
    /// A table belongs here only when its rows mean something in a hotel without players.
    /// </summary>
    private static readonly Dictionary<string, string> KEPT = new(StringComparer.Ordinal)
    {
        ["asset_broken_ignores"] = "player_id",
        ["asset_publishes"] = "player_id",
        ["catalog_backups"] = "player_id",
        ["client_releases"] = "player_id",
        ["content_packs"] = "room_owner",
        ["gamedata_change_sets"] = "player_id",
        ["gamedata_themes"] = "audience_players",
        ["server_setting_changes"] = "player_id",
    };

    private readonly SqliteDb _db = new();
    private readonly TurboDbContext _context;
    private readonly string _script = SqlFiles.Read(SqlFiles.REMOVE_ALL_PLAYERS);
    private readonly HashSet<string> _emptied;

    public RemoveAllPlayersSqlTests()
    {
        _context = _db.CreateDbContext();
        _emptied = [.. Emptied().Matches(_script).Select(x => x.Groups["table"].Value)];
    }

    public void Dispose()
    {
        _context.Dispose();
        _db.Dispose();
    }

    /// <summary>
    /// By its relations, to a player or to anything else the script empties (a room, a guild, a
    /// furni), and by its columns: a ledger or a log names a player without a relation.
    /// </summary>
    [Fact]
    public void Every_table_with_something_of_a_players_is_emptied_or_kept_on_purpose()
    {
        _emptied.Should().Contain("players");

        var missed = _context
            .Model.GetEntityTypes()
            .Where(x => !_emptied.Contains(Table(x)) && !KEPT.ContainsKey(Table(x)))
            .SelectMany(x =>
                x.GetForeignKeys()
                    .Where(key => _emptied.Contains(Table(key.PrincipalEntityType)))
                    .Select(key => $"{Table(x)} -> {Table(key.PrincipalEntityType)}")
                    .Concat(
                        x.GetProperties()
                            .Where(property => NamesSomeone().IsMatch(property.Name))
                            .Select(property => $"{Table(x)}.{property.GetColumnName()}")
                    )
            );

        string.Join(", ", missed)
            .Should()
            .BeEmpty(
                "remove-all-players.sql empties it, or it is the hotel's setup and the script takes the player out of it"
            );
    }

    [Fact]
    public void The_setup_it_keeps_no_longer_names_a_player()
    {
        _emptied.Should().NotIntersectWith(KEPT.Keys);

        var named = KEPT.Where(x =>
                !Regex.IsMatch(
                    _script,
                    $@"^UPDATE {x.Key} SET {x.Value} = (0|NULL|'\[\]');",
                    RegexOptions.Multiline
                )
            )
            .Select(x => x.Key);

        string.Join(", ", named).Should().BeEmpty("the id it holds is the next player's");
    }

    /// <summary>A table renamed or dropped stops the script halfway on a real server.</summary>
    [Fact]
    public void It_empties_only_tables_there_are()
    {
        _emptied.Should().BeSubsetOf(_context.Model.GetEntityTypes().Select(Table));
    }

    private static string Table(IReadOnlyEntityType type) => type.GetTableName()!;

    [GeneratedRegex(@"^(?:TRUNCATE TABLE|DELETE FROM) (?<table>\w+);", RegexOptions.Multiline)]
    private static partial Regex Emptied();

    [GeneratedRegex("Player|Room|Guild")]
    private static partial Regex NamesSomeone();
}

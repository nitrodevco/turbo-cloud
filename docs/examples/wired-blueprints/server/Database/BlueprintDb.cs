using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;

namespace WiredBlueprints;

/// <summary>
/// The plugin's tables, named with its manifest's TablePrefix. Found as the plugin loads, which
/// runs its migrations (<c>server/Database/Migrations</c>).
/// </summary>
public sealed class BlueprintDb : PluginDbContextBase<BlueprintDb>
{
    public DbSet<BlueprintRow> Blueprints => Set<BlueprintRow>();

    protected override void OnModelCreating(ModelBuilder mb)
    {
        mb.Entity<BlueprintRow>().HasIndex(x => new { x.RoomId, x.BlueprintId }).IsUnique();

        base.OnModelCreating(mb);
    }
}

/// <summary>One blueprint of a room: the drawing as <see cref="BlueprintJson"/> writes it.</summary>
[Table("blueprints")]
public sealed class BlueprintRow
{
    public int Id { get; set; }

    public int RoomId { get; set; }

    [MaxLength(64)]
    public string BlueprintId { get; set; } = string.Empty;

    [MaxLength(64)]
    public string Name { get; set; } = string.Empty;

    [Column(TypeName = "longtext")]
    public string Json { get; set; } = string.Empty;
}

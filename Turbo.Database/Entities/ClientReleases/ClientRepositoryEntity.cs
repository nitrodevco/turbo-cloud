using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Turbo.Database.Entities.ClientReleases;

/// <summary>The git repository the server builds the client from. A hotel has one, or none.</summary>
[Table("client_repositories")]
public class ClientRepositoryEntity : TurboEntity
{
    public const int URL_MAX_LENGTH = 512;
    public const int BRANCH_MAX_LENGTH = 255;
    public const int USER_MAX_LENGTH = 128;
    public const int COMMIT_MAX_LENGTH = 64;

    /// <summary>Its web address (<c>https://</c>), as <c>git clone</c> takes it.</summary>
    [Column("url")]
    [MaxLength(URL_MAX_LENGTH)]
    public required string Url { get; set; }

    [Column("branch")]
    [MaxLength(BRANCH_MAX_LENGTH)]
    public required string Branch { get; set; }

    /// <summary>The user name sent with the token; empty for the one most hosts take.</summary>
    [Column("user")]
    [MaxLength(USER_MAX_LENGTH)]
    public string User { get; set; } = "";

    /// <summary>The access token a private repository is read with, sealed; null when it has none.</summary>
    [Column("token")]
    public byte[]? Token { get; set; }

    /// <summary>
    /// The newest commit that was built, or that was there without being built because pushes do not
    /// deploy by themselves. A push is anything else the branch is at. Null asks the server to
    /// build what is there at its next look.
    /// </summary>
    [Column("seen_commit")]
    [MaxLength(COMMIT_MAX_LENGTH)]
    public string? SeenCommit { get; set; }
}

using FluentAssertions;
using Turbo.Database.Backups;
using Xunit;

namespace Turbo.Tests.Database;

/// <summary><c>Turbo.Main backup</c> and <c>restore</c>: what is a command, what is the file, what is left for the host.</summary>
public sealed class BackupCommandLineTests
{
    [Theory]
    [InlineData("backup hotel.sql.gz", true)]
    [InlineData("RESTORE hotel.sql.gz", true)]
    [InlineData("--backup", false)]
    [InlineData("backups", false)]
    [InlineData("", false)]
    public void OnlyTheFirstWordIsTheCommand(string line, bool expected) =>
        BackupCommandLine
            .IsBackupCommand(line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Should()
            .Be(expected);

    [Fact]
    public void TheFileComesFirst_AndASettingReachesTheHost()
    {
        var backup = BackupCommandLine.Parse(["backup", "a.sql.gz", "--check", "--Turbo:X=1"]);

        backup.Restore.Should().BeFalse();
        backup.Path.Should().Be("a.sql.gz");
        backup.Check.Should().BeTrue();
        backup.Error.Should().BeNull();
        backup.HostArgs.Should().Equal("--Turbo:X=1");

        BackupCommandLine.Parse(["restore", "a.sql.gz"]).Restore.Should().BeTrue();
    }

    [Fact]
    public void AFileIsNeeded_AndOnlyABackupIsChecked()
    {
        BackupCommandLine.Parse(["restore"]).Error.Should().Contain("needs a file");
        BackupCommandLine.Parse(["backup", "--check"]).Error.Should().Contain("needs a file");
        BackupCommandLine.Parse(["backup", "--help"]).Error.Should().BeNull();
        BackupCommandLine
            .Parse(["restore", "a.sql.gz", "--check"])
            .Error.Should()
            .Contain("goes with backup");
    }
}

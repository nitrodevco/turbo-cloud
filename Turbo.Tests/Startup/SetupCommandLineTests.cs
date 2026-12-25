using FluentAssertions;
using Turbo.Main.Startup;
using Xunit;

namespace Turbo.Tests.Startup;

/// <summary><c>Turbo.Main setup</c>: what is a command, what is an option, what is left for the host.</summary>
public sealed class SetupCommandLineTests
{
    [Theory]
    [InlineData("setup", true)]
    [InlineData("SETUP --no-owner", true)]
    [InlineData("--setup", false)]
    [InlineData("", false)]
    public void OnlyTheFirstWordIsTheCommand(string line, bool expected) =>
        SetupCommandLine
            .IsSetupCommand(line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Should()
            .Be(expected);

    [Fact]
    public void WithNoOptionsItAsksForEverything()
    {
        var options = SetupCommandLine.Parse(["setup"]);

        options.Data.Should().BeNull();
        options.Owner.Should().BeNull();
        options.NoOwner.Should().BeFalse();
        options.Error.Should().BeNull();
        options.HostArgs.Should().BeEmpty();
    }

    [Fact]
    public void WhatToLeaveOutStartsWithADash_AndIsNotTakenForAnOption()
    {
        var options = SetupCommandLine.Parse([
            "setup",
            "--DATA",
            "-quests,-campaigns",
            "--owner",
            "Alice",
            "--Turbo:Database:ConnectionString=server=db",
        ]);

        options.Error.Should().BeNull();
        options.Data.Should().Be("-quests,-campaigns");
        options.Owner.Should().Be("Alice");
        options.HostArgs.Should().Equal("--Turbo:Database:ConnectionString=server=db");
    }

    [Theory]
    [InlineData("setup --data", "--data needs")]
    [InlineData("setup --data --no-owner", "--data needs")]
    [InlineData("setup --owner", "--owner needs")]
    [InlineData("setup --owner --data all", "--owner needs")]
    [InlineData("setup --owner Alice --no-owner", "cannot be used together")]
    [InlineData("setup --owner Alice --discord", "--discord needs a Discord user ID")]
    [InlineData("setup --owner Alice --discord alice.discord", "not a username")]
    [InlineData("setup --no-owner --discord 123456789012345678", "--discord is the owner's")]
    public void ACommandLineItCannotRunSaysWhy(string line, string error) =>
        SetupCommandLine.Parse(line.Split(' ')).Error.Should().Contain(error);

    [Fact]
    public void ABlankNameIsAMistake_NotNobody()
    {
        SetupCommandLine.Parse(["setup", "--owner", " "]).Error.Should().Contain("--owner needs");
        SetupCommandLine.Parse(["setup", "--data", ""]).Error.Should().Contain("--data needs");
    }

    [Fact]
    public void TheUsageNamesEveryOption() =>
        SetupCommandLine
            .USAGE.Should()
            .Contain("--data <groups>")
            .And.Contain("--owner <name>")
            .And.Contain("--discord <id>")
            .And.Contain("--no-owner");
}

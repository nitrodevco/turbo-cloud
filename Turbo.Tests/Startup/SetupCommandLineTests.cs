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
        options.HotelFile.Should().BeNull();
        options.OwnerLink.Should().Be(SetupOwnerLink.WhenNobodyIs);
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
            "--hotel",
            "hotel.json",
            "--owner",
            "--Turbo:Database:ConnectionString=server=db",
        ]);

        options.Error.Should().BeNull();
        options.Data.Should().Be("-quests,-campaigns");
        options.HotelFile.Should().Be("hotel.json");
        options.OwnerLink.Should().Be(SetupOwnerLink.Always);
        options.HostArgs.Should().Equal("--Turbo:Database:ConnectionString=server=db");
    }

    [Theory]
    [InlineData("setup --data", "--data needs")]
    [InlineData("setup --data --no-owner", "--data needs")]
    [InlineData("setup --hotel", "--hotel needs a file")]
    [InlineData("setup --hotel --data all", "--hotel needs a file")]
    [InlineData("setup --owner --no-owner", "cannot be used together")]
    public void ACommandLineItCannotRunSaysWhy(string line, string error) =>
        SetupCommandLine.Parse(line.Split(' ')).Error.Should().Contain(error);

    [Fact]
    public void ABlankAnswerIsAMistake_NotNothing()
    {
        SetupCommandLine.Parse(["setup", "--hotel", " "]).Error.Should().Contain("--hotel needs");
        SetupCommandLine.Parse(["setup", "--data", ""]).Error.Should().Contain("--data needs");
    }

    [Fact]
    public void TheUsageNamesEveryOption() =>
        SetupCommandLine
            .USAGE.Should()
            .Contain("--data <groups>")
            .And.Contain("--hotel <file>")
            .And.Contain("--owner ")
            .And.Contain("--no-owner");
}

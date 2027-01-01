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
        options.OnlyAddresses.Should().BeFalse();
        options.OwnerLink.Should().Be(SetupOwnerLink.Always);
        options.HostArgs.Should().Equal("--Turbo:Database:ConnectionString=server=db");
    }

    [Fact]
    public void TheAddressesAlone_AreAFileOfTheirOwn()
    {
        var options = SetupCommandLine.Parse(["setup", "--addresses", "hotel.json"]);

        options.Error.Should().BeNull();
        options.HotelFile.Should().Be("hotel.json");
        options.OnlyAddresses.Should().BeTrue();
    }

    [Fact]
    public void WhatTheClientIsBuiltFrom_IsAFileToo()
    {
        var options = SetupCommandLine.Parse(["setup", "--data", "none", "--client", "a.json"]);

        options.Error.Should().BeNull();
        options.ClientFile.Should().Be("a.json");
        options.HotelFile.Should().BeNull();
    }

    [Theory]
    [InlineData("setup --data", "--data needs")]
    [InlineData("setup --data --no-owner", "--data needs")]
    [InlineData("setup --hotel", "--hotel needs a file")]
    [InlineData("setup --hotel --data all", "--hotel needs a file")]
    [InlineData("setup --addresses", "--addresses needs a file")]
    [InlineData("setup --client --no-owner", "--client needs a file")]
    [InlineData("setup --hotel a --addresses b", "cannot be used together")]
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
            // scripts/linux looks for this one, to see whether the server is new enough for it.
            .And.Contain("--addresses <file>")
            .And.Contain("--client <file>")
            .And.Contain("--owner ")
            .And.Contain("--no-owner");
}

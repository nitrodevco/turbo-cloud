using FluentAssertions;
using Turbo.Main.Startup;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Startup;

/// <summary>
/// The SQL files <c>setup</c> offers: every one in the repository is beside the server, says what it
/// holds in its first lines, and can be had, or left out, by name.
/// </summary>
public sealed class StartingDataTests
{
    private static readonly IReadOnlyList<StartingDataFile> FILES = StartingData.In(
        StartingData.Folder
    );

    private static IEnumerable<string> Picked(string? wanted) =>
        StartingData.Pick(FILES, wanted).Files.Select(x => x.Name);

    [Fact]
    public void EveryFileOfTheRepository_IsShippedBesideTheServer() =>
        FILES
            .Select(x => $"fresh-start/{x.Name}.sql")
            .Should()
            .Equal(SqlFiles.FreshStart())
            .And.NotBeEmpty();

    [Fact]
    public void EveryFileSaysWhatItHolds_AndWhetherAHotelCanDoWithout()
    {
        FILES
            .Should()
            .AllSatisfy(x =>
            {
                x.About.Should().EndWith(".").And.NotContain("--").And.NotContain("Optional");
                x.About.Length.Should().BeInRange(10, 200);
            });
        FILES
            .Where(x => x.Optional)
            .Select(x => x.Name)
            .Should()
            .Equal(
                "achievements",
                "campaigns",
                "daily-tasks",
                "quests",
                "recycler",
                "reward-tracks"
            );
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ALL")]
    public void EverythingIsWhatNothingInParticularMeans(string? wanted) =>
        Picked(wanted).Should().Equal(FILES.Select(x => x.Name));

    [Fact]
    public void SomeAreHadByName_OrLeftOutWithADash()
    {
        Picked("none").Should().BeEmpty();
        Picked("pets, Permissions").Should().Equal("permissions", "pets");
        Picked("-quests -campaigns")
            .Should()
            .Equal(FILES.Select(x => x.Name).Except(["quests", "campaigns"]));
    }

    [Theory]
    [InlineData("permission", "There is no 'permission'")]
    [InlineData("-quest", "There is no 'quest'")]
    [InlineData("pets,none", "There is no 'none'")]
    [InlineData("pets,-quests", "either the ones to have or")]
    public void WhatCannotBePickedSaysWhy_AndPicksNothing(string wanted, string error)
    {
        var (files, said) = StartingData.Pick(FILES, wanted);

        files.Should().BeEmpty();
        said.Should().Contain(error);
    }

    [Fact]
    public void AFolderThatIsNotThereHasNoFiles() =>
        StartingData
            .In(Path.Combine(AppContext.BaseDirectory, "no-such-folder"))
            .Should()
            .BeEmpty();
}

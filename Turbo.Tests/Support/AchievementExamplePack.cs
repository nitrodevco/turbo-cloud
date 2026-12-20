using Turbo.Primitives.Achievements;
using Turbo.Primitives.Players.Wallet;

namespace Turbo.Tests.Support;

/// <summary>
/// The example pack of <c>docs/examples/achievements</c>, embedded in the test assembly as it is
/// written, so what the docs show is what the tests install.
/// </summary>
internal static class AchievementExamplePack
{
    /// <summary>The badge of every level of its two achievements.</summary>
    public static readonly string[] BADGES =
    [
        "ACH_TwelveDaysOfChristmas1",
        "ACH_TwelveDaysOfChristmas2",
        "ACH_TwelveDaysOfChristmas3",
        "ACH_TwelveDaysOfChristmas4",
        "ACH_ChristmasRooms1",
        "ACH_ChristmasRooms2",
    ];

    /// <summary>Its <c>content/achievements.json</c>.</summary>
    public static string Achievements => Read("achievements.json");

    /// <summary>Its <c>gamedata/external_texts.txt</c>, which a loaded plugin gives the hotel.</summary>
    public static Dictionary<string, string> Texts =>
        Read("external_texts.txt")
            .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(x => !x.StartsWith('#'))
            .Select(x => x.Split('=', 2))
            .ToDictionary(x => x[0], x => x[1], StringComparer.Ordinal);

    /// <summary>Gives a hotel what the pack's achievements name: its texts and their badge images.</summary>
    public static void Prepare(AchievementHotel hotel)
    {
        foreach (var (key, text) in Texts)
            hotel.Texts[key] = text;

        hotel.AddBadges(BADGES);
        hotel.Currencies.Add(CurrencyKind.ActivityPoints(0));
    }

    /// <summary>One of its achievements as a hotel that has what it names publishes it.</summary>
    public static async Task<AchievementDefinition> PublishedAsync(string key, CancellationToken ct)
    {
        using var hotel = new AchievementHotel();

        Prepare(hotel);
        await hotel.InstallAsync(Achievements, ct);

        return (await hotel.StoredAsync(ct)).Single(x => x.Key == key);
    }

    private static string Read(string file)
    {
        using var stream = typeof(AchievementExamplePack).Assembly.GetManifestResourceStream(
            "Examples.Achievements." + file
        );
        using var reader = new StreamReader(
            stream ?? throw new InvalidOperationException($"The example pack has no {file}.")
        );

        return reader.ReadToEnd();
    }
}

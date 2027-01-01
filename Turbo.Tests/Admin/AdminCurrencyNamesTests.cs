using FluentAssertions;
using Turbo.Admin.Content;
using Turbo.Database.Entities.Catalog;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Players.Enums.Wallet;
using Turbo.Primitives.Texts;
using Turbo.Tests.Catalog;
using Xunit;

namespace Turbo.Tests.Admin;

/// <summary>
/// What a kind of activity points is called when an import adds it: the text the hotel's client
/// shows for it, written as <c>:give</c> takes a name; without one, the seasonal id, the name the
/// server knows the number by, or the number. Never a name a currency has already.
/// </summary>
public sealed class AdminCurrencyNamesTests : IDisposable
{
    private readonly CatalogFixture _catalog = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _catalog.Dispose();

    /// <summary>The name of a number in a hotel whose client has these variables and this text for it.</summary>
    private async Task<string> NameAsync(int type, string? seasonalId, string? text)
    {
        var variables = new Dictionary<string, string>();

        if (seasonalId is not null)
        {
            variables[$"activitypoint.name.{type}"] =
                $"\"${{seasonalcurrency.id.{type}}}.currency.name\"";
            variables[$"seasonalcurrency.id.{type}"] = $"\"{seasonalId}\"";
        }

        var texts = new Dictionary<string, string>();

        if (text is not null)
            texts[$"{seasonalId}.currency.name"] = text;

        _catalog.Fakes.Handlers["GetValuesAsync"] = _ =>
            Task.FromResult<IReadOnlyDictionary<string, string>>(variables);
        _catalog.Fakes.Handlers["GetTextsAsync"] = _ => Task.FromResult(new HotelTexts(texts));

        var names = await new AdminCurrencyNames(
            _catalog.Db,
            _catalog.Fakes.Create<IGamedataVariableService>(),
            _catalog.Fakes.Create<IHotelTextProvider>()
        ).NamesAsync([type], Ct);

        return names[type];
    }

    [Theory]
    [InlineData(104, "letter", "Letters", "letters")]
    [InlineData(105, "easter_eggs", "Easter Eggs", "easter_eggs")]
    [InlineData(101, "truffles", "Brigadeiro", "brigadeiro")]
    // Accents go; a letter that can't be typed without one leaves it to the id.
    [InlineData(101, "hearts", "Cora\u00e7\u00f5es", "coracoes")]
    [InlineData(101, "stars", "\u0417\u0432\u0451\u0437\u0434\u044b", "stars")]
    // No text, then no variables either.
    [InlineData(104, "letter", null, "letter")]
    [InlineData(3, null, null, "shells")]
    [InlineData(104, null, null, "points_104")]
    // The fixture's hotel has diamonds (5) already.
    [InlineData(105, "gems", "Diamonds", "diamonds_105")]
    public async Task A_currency_is_named_as_the_client_names_it(
        int type,
        string? seasonalId,
        string? text,
        string name
    ) => (await NameAsync(type, seasonalId, text)).Should().Be(name);

    [Fact]
    public async Task A_name_longer_than_one_may_be_is_cut_with_its_number_kept()
    {
        var text = new string('a', 40);

        (await NameAsync(104, "long", text)).Should().Be(new string('a', 32));

        _catalog.Db.Insert(
            new CurrencyTypeEntity
            {
                Name = new string('a', 32),
                CurrencyType = CurrencyType.ActivityPoints,
                ActivityPointType = 103,
                Enabled = true,
            }
        );

        (await NameAsync(104, "long", text)).Should().Be($"{new string('a', 28)}_104");
    }
}

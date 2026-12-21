using System;
using System.Collections.Generic;
using System.Linq;

namespace Turbo.Primitives.Plugins.Content;

/// <summary>
/// How a section names what an item lacks (<see cref="IContentSection.MissingAsync"/>) where
/// what arrives later is matched to it (<see cref="IPluginContentRetry"/>): both sides spell the
/// name here, so an item that waits for a furni is found when that furni is made. A section
/// whose rows another's items wait for names them the same way (<see cref="IContentSection.Brings"/>).
/// </summary>
public static class ContentNames
{
    /// <summary>
    /// The section of the catalog's pages, which sections of other assemblies ask after in an
    /// uninstall's plan: a furni an offer on a page that goes sells is not held by it.
    /// </summary>
    public const string CATALOG_PAGES = "catalog-pages";

    /// <summary>The section of the reward tracks, asked after as <see cref="CATALOG_PAGES"/> is: a prize of a track that goes holds no furni.</summary>
    public const string REWARD_TRACKS = "reward-tracks";

    /// <summary>A furni, by its classname.</summary>
    public static string Furni(string className) => $"furni {className}";

    /// <summary>A currency, by what it is (<c>CurrencyKeys.KeyOf</c>: <c>activity_points:5</c>).</summary>
    public static string Currency(string key) => $"currency {key}";

    /// <summary>A catalog page, by its internal name.</summary>
    public static string CatalogPage(string name) => $"catalog page {name}";

    /// <summary>
    /// One of a section's rows, by the id the hotel gave it: how an uninstall's plan tells a
    /// section which rows of the plugin's later sections go first
    /// (<see cref="IContentSection.PlanRemovalAsync"/>).
    /// </summary>
    public static string Row(string section, string targetId) => $"{section} {targetId}";

    /// <summary>The ids of the rows of <paramref name="section"/> among <paramref name="names"/>, as <see cref="Row"/> named them.</summary>
    public static IEnumerable<string> RowsOf(IEnumerable<string> names, string section) =>
        names
            .Where(x => x.StartsWith($"{section} ", StringComparison.Ordinal))
            .Select(x => x[(section.Length + 1)..]);
}

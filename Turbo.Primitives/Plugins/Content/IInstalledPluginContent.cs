using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;

namespace Turbo.Primitives.Plugins.Content;

/// <summary>
/// What the plugins whose content the hotel has installed bring in one section, read from their
/// folders (<c>docs/packs.md</c>). A domain reads it for what a pack gives a row the hotel makes
/// later: the furni library gives a crafting table it imports the recipes a pack installed before
/// has for it. The hotel's rows themselves are read from the hotel, never from here.
/// </summary>
public interface IInstalledPluginContent
{
    /// <summary>
    /// A number that changes whenever content is installed or taken back, so what was read can
    /// be kept until it does.
    /// </summary>
    public long Revision { get; }

    /// <summary>
    /// The items of the section called <paramref name="section"/> in every plugin whose content
    /// is installed, each as its section reads it from a pack: those the hotel's ledger knows,
    /// without the ones staff removed. Under a key two plugins both have, the item of the first
    /// by plugin key.
    /// </summary>
    public Task<ImmutableArray<ContentItem>> ItemsAsync(string section, CancellationToken ct);
}

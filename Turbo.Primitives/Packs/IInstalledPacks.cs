using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;

namespace Turbo.Primitives.Packs;

/// <summary>
/// What the packs the hotel has installed bring in one section, read from the files the server
/// keeps of them (<c>docs/packs.md</c>). A domain reads it for what a pack gives a row the hotel
/// makes later: the furni library gives a crafting table it imports the recipes a pack installed
/// before has for it. The hotel's rows themselves are read from the hotel, never from here.
/// </summary>
public interface IInstalledPacks
{
    /// <summary>
    /// A number that changes whenever a pack is installed or what waited is given, so what was
    /// read can be kept until it does.
    /// </summary>
    public long Revision { get; }

    /// <summary>
    /// The items of the section called <paramref name="section"/> in every pack the hotel has,
    /// each as its section reads it: those the hotel's ledger knows, without the ones staff
    /// removed. Under a key two packs both have, the item of the first by pack key.
    /// </summary>
    public Task<ImmutableArray<ContentItem>> ItemsAsync(string section, CancellationToken ct);
}

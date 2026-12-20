using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Turbo.Primitives.Plugins.Content;

/// <summary>
/// Gives waiting content another go once what it waited for is in the hotel
/// (<c>docs/packs.md</c>, "Waiting items"). Whoever adds what items may wait for says so here:
/// the furni library, after it makes definitions.
/// </summary>
public interface IPluginContentRetry
{
    /// <summary>
    /// The hotel now has <paramref name="arrived"/>, each named as a section names what an item
    /// lacks (<see cref="ContentNames"/>). Every item that waited for one of them is installed
    /// from its plugin's folder, by the rules an install follows and as the hotel itself. A
    /// retry that fails is logged and never thrown: what arrived is in the hotel either way, and
    /// installing the plugin's content again retries too.
    /// </summary>
    public Task ArrivedAsync(IReadOnlyCollection<string> arrived, CancellationToken ct);
}

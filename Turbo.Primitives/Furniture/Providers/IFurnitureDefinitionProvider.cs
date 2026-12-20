using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Snapshots;

namespace Turbo.Primitives.Furniture.Providers;

public interface IFurnitureDefinitionProvider
{
    /// <summary>
    /// Lookup by id, which is also what the client calls a furni's type. A type the client sent
    /// is read with the kind it names it under
    /// (<see cref="FurnitureDefinitionProviderExtensions.TryGetDefinition"/>).
    /// </summary>
    public FurnitureDefinitionSnapshot? TryGetDefinition(int id);

    /// <summary>Lookup by definition (class) name, case-insensitive.</summary>
    public FurnitureDefinitionSnapshot? TryGetDefinitionByName(string name);

    /// <summary>
    /// At most <paramref name="limit"/> definition names that begin with <paramref name="prefix"/>,
    /// ignoring case, sorted.
    /// </summary>
    public IReadOnlyList<string> FindNames(string prefix, int limit);
    public Task ReloadAsync(CancellationToken ct);
}

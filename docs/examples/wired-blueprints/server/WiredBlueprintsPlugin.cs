using Microsoft.Extensions.DependencyInjection;
using Turbo.Contracts.Plugins;

namespace WiredBlueprints;

/// <summary>
/// Wired drawn as a graph instead of stacked as furni: nodes are wired boxes, wires say what runs
/// after what and where each box takes its furni and users from. A blueprint is compiled to
/// wired stacks (<see cref="BlueprintCompiler"/>) and built as virtual wired in the room
/// (<see cref="BlueprintBuilder"/>), which then runs it as it runs placed wired.
/// See <c>docs/examples/wired-blueprints/README.md</c>.
/// </summary>
public sealed class WiredBlueprintsPlugin : TurboPlugin
{
    protected override void Services(IServiceCollection services) =>
        services.AddSingleton<IBlueprintStore, DbBlueprintStore>().AddSingleton<BlueprintCatalog>();
}

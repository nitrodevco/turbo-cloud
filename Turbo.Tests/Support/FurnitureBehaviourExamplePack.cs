using Turbo.Gamedata.Furniture.Behaviours;

namespace Turbo.Tests.Support;

/// <summary>
/// The example pack of <c>docs/examples/furniture-behaviours</c>: two fridges and an ice cream
/// machine, a club gift box and a pinata, and a crafting table.
/// </summary>
internal static class FurnitureBehaviourExamplePack
{
    /// <summary>Its <c>content/furniture-behaviours.json</c>.</summary>
    public static string Behaviours =>
        ExampleFiles.Read("FurnitureBehaviours.furniture-behaviours.json");

    /// <summary>A hotel's installed content with the pack in it.</summary>
    public static InstalledPackItems Installed()
    {
        var installed = new InstalledPackItems();

        installed.Install(FurnitureBehaviourContentSection.NAME, Behaviours, "furni");

        return installed;
    }

    /// <summary>What the furni library knows furni to do on a hotel with the pack installed.</summary>
    public static async Task<FurnitureBehaviourSet> SetAsync(CancellationToken ct) =>
        await new FurnitureBehaviourLibrary(Installed()).GetAsync(ct);
}

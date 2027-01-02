namespace Turbo.Primitives.Players.Enums;

/// <summary>What the client's hint arrow can point at; <see cref="None"/> takes the arrow away.</summary>
public enum ClientHintElementType
{
    None,
    Navigator,
    MeMenu,
    Inventory,
    Catalog,
    Credits,
}

public static class ClientHintElementTypeExtensions
{
    /// <summary>The key the client's own windows register the element under (<c>HintManager</c>).</summary>
    public static string ToKey(this ClientHintElementType element) =>
        element switch
        {
            ClientHintElementType.Navigator => "NAVIGATOR",
            ClientHintElementType.MeMenu => "MEMENU",
            ClientHintElementType.Inventory => "INVENTORY",
            ClientHintElementType.Catalog => "CATALOGUE",
            ClientHintElementType.Credits => "credit_count",
            _ => string.Empty,
        };
}

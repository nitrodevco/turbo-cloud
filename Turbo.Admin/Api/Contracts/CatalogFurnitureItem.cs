namespace Turbo.Admin.Api.Contracts;

/// <summary>A furniture definition an offer can give: its id, class name and floor or wall.</summary>
public sealed record CatalogFurnitureItem(int Id, string Name, string Type);

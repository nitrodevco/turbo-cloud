namespace Turbo.Admin.Content.Sections;

/// <summary>
/// An event category of the navigator in a plugin's <c>content/event-categories.json</c>: its
/// number (its key, and what the client titles it by:
/// <c>navigator.searchcode.title.eventcategory__&lt;number&gt;</c>), the name staff know it by,
/// and whether players can pick it for an event (yes when left out).
/// </summary>
internal sealed record EventCategoryContentItem(int? Number, string? Name, bool? Visible);

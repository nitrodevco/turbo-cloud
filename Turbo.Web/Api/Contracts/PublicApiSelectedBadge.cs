namespace Turbo.Web.Api.Contracts;

/// <summary>A badge a player wears, with the slot it is worn in (from 1) and the hotel's texts for it.</summary>
public sealed record PublicApiSelectedBadge(
    int BadgeIndex,
    string Code,
    string Name,
    string Description
);

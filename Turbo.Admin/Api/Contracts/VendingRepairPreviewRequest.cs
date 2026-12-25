namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// The definitions to preview the known vending repairs of, a page (from 0) at a time; without
/// ids, every one that needs it.
/// </summary>
public sealed record VendingRepairPreviewRequest(int[]? Ids, int? Page);

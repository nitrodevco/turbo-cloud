using System;

namespace Turbo.Primitives.Catalog.Editing;

/// <summary>
/// A backup of the catalog, to download: <see cref="Data"/> is JSON, the pages as a tree, each
/// with its offers and each offer with its products, then the front page's featured items, every
/// column of every row under its column's name in camel case.
/// </summary>
public sealed record CatalogBackupFile(int Id, DateTime TakenAtUtc, byte[] Data);

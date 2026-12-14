using System;

namespace Turbo.Primitives.Catalog.Editing;

/// <summary>
/// A backup of the catalog as it is kept, to download: <see cref="Data"/> is gzipped JSON, each
/// table under its name in the database and each row's columns under their property names.
/// </summary>
public sealed record CatalogBackupFile(int Id, DateTime TakenAtUtc, byte[] Data);

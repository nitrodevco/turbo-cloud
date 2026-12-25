using System;
using System.Collections.Generic;

namespace Turbo.Habbo.Client;

/// <summary>
/// A release downloaded and checked: the address its archive came from, its listing (null for an
/// older release, a zip), the id its own manifest gives it, when it was built, the files the
/// manifest lists, and how large its <c>app.asar</c> is.
/// </summary>
public sealed record HabboClientDownload(
    string Source,
    HabboClientListing? Listing,
    string? ReleaseId,
    DateTime? BuiltAt,
    IReadOnlyList<HabboClientReleaseFile> Files,
    long Size
);

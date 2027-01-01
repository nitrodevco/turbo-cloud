using System;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Turbo.Primitives.Updates.Enums;
using Turbo.Primitives.Updates.Snapshots;

namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// The newest version of a part to put live: <c>hotel</c> (the server, the panel and the website), <c>client</c>
/// or <c>imager</c>. With <c>anyway</c> also when it would not load a plugin that is installed, or deletes data.
/// </summary>
public sealed record UpdateRequest(string? Part, bool Anyway = false);

/// <summary>The parts that update by themselves, and the time of day (<c>HH:mm</c>); null for as soon as there is something new.</summary>
public sealed record UpdateAutomaticRequest(string[]? Parts, string? At);

/// <summary>A change a newer version brings (<c>HotelUpdateCommitSnapshot</c>).</summary>
public sealed record UpdateCommitResponse(
    string Repository,
    string Commit,
    string Title,
    DateTime At
);

/// <summary>
/// A part as the updater last saw it (<c>HotelUpdatePartSnapshot</c>): <c>state</c> is <c>current</c>,
/// <c>available</c>, <c>waiting</c>, <c>postponed</c> or <c>failed</c>.
/// </summary>
public sealed record UpdatePartResponse(
    string Part,
    string State,
    string Branch,
    string Live,
    DateTime? LiveAt,
    string Newest,
    DateTime? NewestAt,
    UpdateCommitResponse[] Commits,
    int CommitCount,
    bool Restarts,
    string Message
)
{
    public static UpdatePartResponse From(HotelUpdatePartSnapshot part) =>
        new(
            UpdateNames.Of(part.Part),
            UpdateNames.Of(part.State),
            part.Branch,
            part.Live,
            part.LiveAt,
            part.Newest,
            part.NewestAt,
            [
                .. part.Commits.Select(x => new UpdateCommitResponse(
                    x.Repository,
                    x.Commit,
                    x.Title,
                    x.At
                )),
            ],
            part.CommitCount,
            part.Restarts,
            part.Message
        );
}

/// <summary>
/// The update under way (<c>HotelUpdateRunSnapshot</c>): <c>step</c> is <c>building</c>, <c>checking</c>,
/// <c>counting</c>, <c>backingUp</c>, <c>migrating</c>, <c>starting</c> or <c>restoring</c>.
/// </summary>
public sealed record UpdateRunResponse(
    string Part,
    string Step,
    DateTime Since,
    string By,
    string Log
);

/// <summary>
/// How the last update ended (<c>HotelUpdateResultSnapshot</c>): <c>outcome</c> is <c>updated</c>, <c>nothing</c>,
/// <c>waiting</c>, <c>postponed</c> or <c>failed</c>.
/// </summary>
public sealed record UpdateResultResponse(
    string Part,
    string Outcome,
    DateTime At,
    string By,
    string Message,
    string Log
);

/// <summary>The hotel's updates (<c>HotelUpdatesSnapshot</c>).</summary>
public sealed record UpdatesResponse(
    bool Listens,
    bool Asked,
    DateTime? CheckedAt,
    UpdatePartResponse[] Parts,
    UpdateRunResponse? Running,
    UpdateResultResponse? Last,
    string[] Automatic,
    string? At
)
{
    public const string TIME_FORMAT = "HH:mm";

    public static UpdatesResponse From(HotelUpdatesSnapshot updates) =>
        new(
            updates.Listens,
            updates.Asked,
            updates.CheckedAt,
            [.. updates.Parts.Select(UpdatePartResponse.From)],
            updates.Running is { } run
                ? new UpdateRunResponse(
                    UpdateNames.Of(run.Part),
                    UpdateNames.Of(run.Step),
                    run.Since,
                    run.By,
                    run.Log
                )
                : null,
            updates.Last is { } last
                ? new UpdateResultResponse(
                    UpdateNames.Of(last.Part),
                    UpdateNames.Of(last.Outcome),
                    last.At,
                    last.By,
                    last.Message,
                    last.Log
                )
                : null,
            [.. updates.Automatic.Parts.Select(UpdateNames.Of)],
            updates.Automatic.At?.ToString(TIME_FORMAT, CultureInfo.InvariantCulture)
        );
}

/// <summary>What an update wrote.</summary>
public sealed record UpdateLogResponse(string Text);

/// <summary>The names these contracts have for the updater's enums.</summary>
internal static class UpdateNames
{
    public static string Of<T>(T value)
        where T : struct, Enum => JsonNamingPolicy.CamelCase.ConvertName(value.ToString());

    /// <summary>The parts named, or null when one of them is none.</summary>
    public static ImmutableArray<HotelUpdatePart>? Parts(string[]? names)
    {
        var parts = Enum.GetValues<HotelUpdatePart>().ToDictionary(Of);

        return (names ?? []).All(x => x is not null && parts.ContainsKey(x))
            ? [.. (names ?? []).Select(x => parts[x]).Distinct()]
            : null;
    }
}

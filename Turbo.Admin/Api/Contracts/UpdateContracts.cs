using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Turbo.Primitives.Updates.Enums;
using Turbo.Primitives.Updates.Snapshots;

namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// The newest version of the hotel (the server, the panel and the website) to put live. With <c>anyway</c> also when
/// it would not load a plugin that is installed, or deletes data.
/// </summary>
public sealed record UpdateRequest(bool Anyway = false);

/// <summary>Whether the hotel updates by itself, and the time of day (<c>HH:mm</c>); null for as soon as there is something new.</summary>
public sealed record UpdateAutomaticRequest(bool Enabled, string? At);

/// <summary>A change a newer version brings (<c>HotelUpdateCommitSnapshot</c>).</summary>
public sealed record UpdateCommitResponse(
    string Repository,
    string Commit,
    string Title,
    DateTime At
);

/// <summary>
/// What is live and what is newest (<c>HotelUpdateVersionSnapshot</c>): <c>state</c> is <c>current</c>,
/// <c>available</c>, <c>waiting</c>, <c>postponed</c> or <c>failed</c>.
/// </summary>
public sealed record UpdateVersionResponse(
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
    public static UpdateVersionResponse From(HotelUpdateVersionSnapshot version) =>
        new(
            UpdateNames.Of(version.State),
            version.Branch,
            version.Live,
            version.LiveAt,
            version.Newest,
            version.NewestAt,
            [
                .. version.Commits.Select(x => new UpdateCommitResponse(
                    x.Repository,
                    x.Commit,
                    x.Title,
                    x.At
                )),
            ],
            version.CommitCount,
            version.Restarts,
            version.Message
        );
}

/// <summary>
/// The update under way (<c>HotelUpdateRunSnapshot</c>): <c>step</c> is <c>building</c>, <c>checking</c>,
/// <c>counting</c>, <c>backingUp</c>, <c>migrating</c>, <c>starting</c> or <c>restoring</c>.
/// </summary>
public sealed record UpdateRunResponse(string Step, DateTime Since, string By, string Log);

/// <summary>
/// How the last update ended (<c>HotelUpdateResultSnapshot</c>): <c>outcome</c> is <c>updated</c>, <c>nothing</c>,
/// <c>waiting</c>, <c>postponed</c> or <c>failed</c>.
/// </summary>
public sealed record UpdateResultResponse(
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
    UpdateVersionResponse? Version,
    UpdateRunResponse? Running,
    UpdateResultResponse? Last,
    bool Automatic,
    string? At
)
{
    public const string TIME_FORMAT = "HH:mm";

    public static UpdatesResponse From(HotelUpdatesSnapshot updates) =>
        new(
            updates.Listens,
            updates.Asked,
            updates.CheckedAt,
            updates.Version is { } version ? UpdateVersionResponse.From(version) : null,
            updates.Running is { } run
                ? new UpdateRunResponse(UpdateNames.Of(run.Step), run.Since, run.By, run.Log)
                : null,
            updates.Last is { } last
                ? new UpdateResultResponse(
                    UpdateNames.Of(last.Outcome),
                    last.At,
                    last.By,
                    last.Message,
                    last.Log
                )
                : null,
            updates.Automatic.Enabled,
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
}

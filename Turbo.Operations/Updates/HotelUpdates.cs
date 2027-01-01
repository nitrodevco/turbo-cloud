using System;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Operations.Configuration;
using Turbo.Primitives.Updates;
using Turbo.Primitives.Updates.Enums;
using Turbo.Primitives.Updates.Snapshots;

namespace Turbo.Operations.Updates;

/// <summary>The updater, through the files it reads and writes (<see cref="UpdateFolder"/>).</summary>
internal sealed partial class HotelUpdates(
    IOptionsMonitor<UpdatesConfig> config,
    ILogger<IHotelUpdates> logger
) : IHotelUpdates
{
    private const string TIME_FORMAT = "HH:mm";

    private static readonly JsonSerializerOptions JSON = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public async Task<HotelUpdatesSnapshot> StatusAsync(CancellationToken ct)
    {
        var folder = config.CurrentValue.Directory;

        if (await ReadAsync<Status>(folder, UpdateFolder.STATUS, ct) is not { } status)
            return HotelUpdatesSnapshot.None;

        var running = status.Running is { } run
            ? new HotelUpdateRunSnapshot(
                run.Part,
                await StepAsync(folder, ct).ConfigureAwait(false),
                run.Since,
                run.By ?? string.Empty,
                run.Log ?? string.Empty
            )
            : null;
        var settings = await ReadAsync<Settings>(folder, UpdateFolder.SETTINGS, ct)
            .ConfigureAwait(false);

        return new HotelUpdatesSnapshot(
            status.Listens,
            File.Exists(Path.Combine(folder, UpdateFolder.REQUEST)),
            status.CheckedAt,
            [
                .. (status.Parts ?? []).Select(x =>
                    x with
                    {
                        Commits = x.Commits.IsDefault ? [] : x.Commits,
                        Message = x.Message ?? string.Empty,
                    }
                ),
            ],
            running,
            status.Last,
            new HotelUpdateAutomaticSnapshot(
                [.. settings?.Automatic ?? []],
                TimeOnly.TryParseExact(
                    settings?.At,
                    TIME_FORMAT,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var at
                )
                    ? at
                    : null
            )
        );
    }

    public Task<HotelUpdateRequestResult> UpdateAsync(
        HotelUpdatePart part,
        bool anyway,
        string by,
        CancellationToken ct
    ) => AskAsync(new Request("update", part, anyway, by), ct);

    public Task<HotelUpdateRequestResult> CheckAsync(CancellationToken ct) =>
        AskAsync(new Request("check", null, false, string.Empty), ct);

    private async Task<HotelUpdateRequestResult> AskAsync(Request request, CancellationToken ct)
    {
        var status = await StatusAsync(ct).ConfigureAwait(false);

        if (!status.Listens)
            return HotelUpdateRequestResult.NoUpdater;

        if (status.Asked || status.Running is not null)
            return HotelUpdateRequestResult.Busy;

        await UpdateFolder
            .WriteAsync(
                config.CurrentValue.Directory,
                UpdateFolder.REQUEST,
                JsonSerializer.Serialize(request, JSON),
                ct
            )
            .ConfigureAwait(false);

        return HotelUpdateRequestResult.Asked;
    }

    public async Task<bool> SetAutomaticAsync(
        HotelUpdateAutomaticSnapshot automatic,
        CancellationToken ct
    )
    {
        if (!(await StatusAsync(ct).ConfigureAwait(false)).Listens)
            return false;

        await UpdateFolder
            .WriteAsync(
                config.CurrentValue.Directory,
                UpdateFolder.SETTINGS,
                JsonSerializer.Serialize(
                    new Settings(
                        [.. automatic.Parts.Distinct().Order()],
                        automatic.At?.ToString(TIME_FORMAT, CultureInfo.InvariantCulture)
                    ),
                    JSON
                ),
                ct
            )
            .ConfigureAwait(false);

        return true;
    }

    public async Task<string?> LogAsync(string name, CancellationToken ct)
    {
        var options = config.CurrentValue;

        if (options.Directory.Length == 0 || !LogName().IsMatch(name))
            return null;

        try
        {
            await using var file = new FileStream(
                Path.Combine(options.Directory, UpdateFolder.LOGS, name),
                FileMode.Open,
                FileAccess.Read,
                // The updater may still be writing it.
                FileShare.ReadWrite | FileShare.Delete
            );
            var kept = options.LogKilobytes * 1024L;
            var cut = file.Length > kept;

            if (cut)
                file.Seek(-kept, SeekOrigin.End);

            using var reader = new StreamReader(file, Encoding.UTF8);

            // The line the cut is in, which begins nowhere.
            if (cut)
                await reader.ReadLineAsync(ct).ConfigureAwait(false);

            return await reader.ReadToEndAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    private static async Task<HotelUpdateStep> StepAsync(string folder, CancellationToken ct) =>
        Enum.TryParse<HotelUpdateStep>(
            await UpdateFolder.ReadAsync(folder, UpdateFolder.STEP, ct).ConfigureAwait(false),
            ignoreCase: true,
            out var step
        )
            ? step
            : HotelUpdateStep.Building;

    private async Task<T?> ReadAsync<T>(string folder, string name, CancellationToken ct)
        where T : class
    {
        if (folder.Length == 0)
            return null;

        try
        {
            return await UpdateFolder.ReadAsync(folder, name, ct).ConfigureAwait(false) is { } text
                ? JsonSerializer.Deserialize<T>(text, JSON)
                : null;
        }
        catch (JsonException ex)
        {
            logger.LogError(ex, "{File} in {Folder} can't be read", name, folder);

            return null;
        }
    }

    [GeneratedRegex(@"\A[0-9]{8}-[0-9]{6}-[a-z]+\.log\z")]
    private static partial Regex LogName();

    private sealed record Request(string Kind, HotelUpdatePart? Part, bool Anyway, string By);

    private sealed record Settings(HotelUpdatePart[]? Automatic, string? At);

    private sealed record Status(
        bool Listens,
        DateTime? CheckedAt,
        HotelUpdatePartSnapshot[]? Parts,
        Run? Running,
        HotelUpdateResultSnapshot? Last
    );

    private sealed record Run(HotelUpdatePart Part, DateTime Since, string? By, string? Log);
}

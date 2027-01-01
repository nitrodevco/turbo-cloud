using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Admin.Configuration;
using Turbo.Admin.Links;
using Turbo.Database.Context;
using Turbo.Database.Migrations;

namespace Turbo.Main.Startup;

/// <summary>
/// <c>Turbo.Main setup</c>: gets a new hotel ready, then exits. Its tables are made
/// (<see cref="DatabaseStartup"/>), what a hotel starts with is filled in, all of it or the groups
/// picked (<see cref="StartingData"/>), and it is told where it is (<see cref="SetupHotel"/>) and
/// what its client is built from (<see cref="SetupClient"/>). While
/// nobody owns the hotel, whoever runs it is handed the link they make their account on, which is
/// its owner's (<see cref="AdminOwners"/>). It asks what to fill in when the command line leaves
/// that out, and can be run again: it fills only empty tables and removes nothing. See
/// <c>docs/installation.md</c>.
/// </summary>
internal static class SetupStartup
{
    public static void PrintUsage(ILogger log, string? error)
    {
        if (error is not null)
            log.LogError("{Error}", error);

        // Not through the logger: it puts a message on one line, and this is read, not parsed.
        System.Console.WriteLine(SetupCommandLine.USAGE);
    }

    /// <summary>Returns the process exit code.</summary>
    public static async Task<int> RunCommandAsync(
        IServiceProvider services,
        SetupCommandOptions options,
        string dataFolder,
        SetupConsole console,
        ILogger log,
        CancellationToken ct
    )
    {
        try
        {
            // First, so a file that can't be read changes nothing.
            var hotel = options.HotelFile is { } hotelFile
                ? await SetupFile.ReadAsync<SetupHotelFile>(hotelFile, ct).ConfigureAwait(false)
                : null;
            var client = options.ClientFile is { } clientFile
                ? await SetupFile.ReadAsync<SetupClientFile>(clientFile, ct).ConfigureAwait(false)
                : null;

            await DatabaseStartup.ApplyAsync(services, false, ct).ConfigureAwait(false);

            var (exit, filled) = await FillAsync(services, options.Data, dataFolder, console, ct)
                .ConfigureAwait(false);

            if (exit != DatabaseStartup.EXIT_OK)
                return exit;

            if (hotel is not null)
                await SetupHotel
                    .ApplyAsync(services, hotel, options.OnlyAddresses, console, ct)
                    .ConfigureAwait(false);

            if (filled || hotel is not null)
            {
                console.Say();
                console.Say("Done. Start the server; if it was running, restart it.");
            }

            if (client is not null)
                await SetupClient.ApplyAsync(services, client, console, ct).ConfigureAwait(false);

            await HandOverAsync(services, options.OwnerLink, console, ct).ConfigureAwait(false);

            return DatabaseStartup.EXIT_OK;
        }
        catch (ArgumentException ex)
        {
            log.LogError("{Message}", ex.Message);

            return DatabaseStartup.EXIT_USAGE;
        }
        catch (MigrationException ex)
        {
            log.LogCritical("{Message}", ex.Message);

            return DatabaseStartup.EXIT_FAILED;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogCritical(ex, "The setup stopped unexpectedly");

            return DatabaseStartup.EXIT_FAILED;
        }
    }

    /// <summary>The exit code so far, and whether there was anything to fill in.</summary>
    private static async Task<(int Exit, bool Filled)> FillAsync(
        IServiceProvider services,
        string? wanted,
        string folder,
        SetupConsole console,
        CancellationToken ct
    )
    {
        var files = StartingData.In(folder);

        if (files.Count == 0)
        {
            console.Say($"There is nothing to fill the hotel in with: {folder} has no SQL files.");

            return (DatabaseStartup.EXIT_FAILED, false);
        }

        var (picked, error) = StartingData.Pick(files, wanted ?? AskForData(files, console));

        // An answer is asked for again; an option has nobody to ask.
        while (error is not null && wanted is null)
        {
            console.Say(error);
            (picked, error) = StartingData.Pick(files, console.Ask());
        }

        if (error is not null)
        {
            console.Say(error);

            return (DatabaseStartup.EXIT_USAGE, false);
        }

        if (picked.Count == 0)
            return (DatabaseStartup.EXIT_OK, false);

        console.Say();
        console.Say("Filling in what the hotel starts with:");

        var db = await services
            .GetRequiredService<IDbContextFactory<TurboDbContext>>()
            .CreateDbContextAsync(ct)
            .ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var width = picked.Max(x => x.Name.Length);

        foreach (var file in picked)
        {
            try
            {
                var added = await StartingData.RunAsync(db, file, ct).ConfigureAwait(false);

                var result = added switch
                {
                    > 1 => $"{added} rows",
                    1 => "1 row",
                    _ => "filled in already",
                };

                console.Say($"  {file.Name.PadRight(width)}  {result}");
            }
            catch (DbException ex)
            {
                console.Say(
                    $"  {file.Name.PadRight(width)}  failed, so none of it was kept: {ex.Message}"
                );

                return (DatabaseStartup.EXIT_FAILED, false);
            }
        }

        return (DatabaseStartup.EXIT_OK, true);
    }

    private static string AskForData(IReadOnlyList<StartingDataFile> files, SetupConsole console)
    {
        var width = files.Max(x => x.Name.Length);

        console.Say();
        console.Say("What should the hotel start with?");
        console.Say();

        foreach (var file in files)
            console.Say(
                $"  {file.Name.PadRight(width)}  {file.About}{(file.Optional ? " (optional)" : "")}"
            );

        console.Say();
        console.Say(
            "Press Enter for all of them. Or type the ones to have (permissions pets), the ones to"
        );
        console.Say("leave out with a dash (-quests -campaigns), or none.");

        return console.Ask();
    }

    /// <summary>
    /// The hotel's owner makes their own account, on the panel's setup page: the link is what makes
    /// whoever opens it the owner, so it is only ever shown here, on the server itself.
    /// </summary>
    private static async Task HandOverAsync(
        IServiceProvider services,
        SetupOwnerLink when,
        SetupConsole console,
        CancellationToken ct
    )
    {
        if (when == SetupOwnerLink.Never)
            return;

        console.Say();

        var owners = await services
            .GetRequiredService<AdminOwners>()
            .NamesAsync(ct)
            .ConfigureAwait(false);

        if (owners.Length > 0 && when != SetupOwnerLink.Always)
        {
            console.Say(
                $"The hotel's owner is {string.Join(", ", owners)}. For a link that makes another, or gives one who lost their passkey a new one: Turbo.Main setup --data none --owner"
            );

            return;
        }

        var admin = services.GetRequiredService<IOptions<AdminConfig>>().Value;
        var link = await services
            .GetRequiredService<AdminSetupLinks>()
            .CreateAsync(AdminSetupLinks.NOBODY_YET, ct)
            .ConfigureAwait(false);
        var until = link.ExpiresAtUtc.ToString(
            "yyyy-MM-dd HH:mm 'UTC'",
            CultureInfo.InvariantCulture
        );

        console.Say(
            $"Make your account, which owns the hotel, with this link (it works once, until {until}):"
        );
        console.Say($"  {admin.SetupLinkUrl(link.Token)}");
        console.Say(
            admin.Enabled
                ? "It opens the admin panel, so the server has to be running. Whoever opens it owns the hotel: keep it to yourself."
                : "The admin panel is off: turn on Turbo:Admin:Enabled before you open it. Whoever opens it owns the hotel: keep it to yourself."
        );
    }
}

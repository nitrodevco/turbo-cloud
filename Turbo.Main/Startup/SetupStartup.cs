using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Admin.Configuration;
using Turbo.Admin.Links;
using Turbo.Admin.Players;
using Turbo.Database.Context;
using Turbo.Database.Migrations;
using Turbo.Players.Accounts;
using Turbo.Primitives.Authentication;
using Turbo.Web.Configuration;

namespace Turbo.Main.Startup;

/// <summary>
/// <c>Turbo.Main setup</c>: gets a new hotel ready, then exits. Its tables are made
/// (<see cref="DatabaseStartup"/>), what a hotel starts with is filled in, all of it or the groups
/// picked (<see cref="StartingData"/>), and a player is made its owner (<see cref="HotelOwners"/>),
/// with their Discord account linked if they give it, so they never sign up on the site. They are
/// handed a login link and one for the admin panel. Nobody becomes the owner any other way.
/// It asks for what the command line leaves out, and can be run again: it fills only empty tables
/// and removes nothing. See <c>docs/installation.md</c>.
/// </summary>
internal static class SetupStartup
{
    /// <summary>Where the login ticket goes in the client's address.</summary>
    private const string TICKET = "{ticket}";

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
            await DatabaseStartup.ApplyAsync(services, false, ct).ConfigureAwait(false);

            var exit = await FillAsync(services, options.Data, dataFolder, console, ct)
                .ConfigureAwait(false);

            if (exit == DatabaseStartup.EXIT_OK && !options.NoOwner)
                exit = await MakeOwnerAsync(services, options, console, ct).ConfigureAwait(false);

            if (exit == DatabaseStartup.EXIT_OK)
            {
                console.Say();
                console.Say("Done. Start the server; if it was running, restart it.");
            }

            return exit;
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

    private static async Task<int> FillAsync(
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

            return DatabaseStartup.EXIT_FAILED;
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

            return DatabaseStartup.EXIT_USAGE;
        }

        if (picked.Count == 0)
            return DatabaseStartup.EXIT_OK;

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

                return DatabaseStartup.EXIT_FAILED;
            }
        }

        return DatabaseStartup.EXIT_OK;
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

    private static async Task<int> MakeOwnerAsync(
        IServiceProvider services,
        SetupCommandOptions options,
        SetupConsole console,
        CancellationToken ct
    )
    {
        var name = options.Owner?.Trim();

        if (name is null)
        {
            console.Say();
            console.Say(
                "Who owns the hotel? Type your player's name: a new one, or one the hotel has."
            );
            console.Say("Press Enter to make no one the owner.");
            name = console.Ask();
        }

        var owners = services.GetRequiredService<HotelOwners>();

        while (name.Length > 0)
        {
            var owner = await owners.MakeAsync(name, ct).ConfigureAwait(false);

            if (owner.Error is null)
            {
                console.Say();
                console.Say(
                    $"{(owner.Created ? "Made" : "Found")} {owner.Name} (player {owner.Player}), who is now the hotel's owner, with every permission."
                );

                var linked = await LinkDiscordAsync(services, owner, options, console, ct)
                    .ConfigureAwait(false);

                // They are the owner either way, so they get their links either way.
                await HandOverAsync(services, owner, console, ct).ConfigureAwait(false);

                return linked ? DatabaseStartup.EXIT_OK : DatabaseStartup.EXIT_FAILED;
            }

            console.Say(owner.Error);

            // An answer is asked for again; an option has nobody to ask.
            if (options.Owner is not null)
                return DatabaseStartup.EXIT_FAILED;

            name = console.Ask();
        }

        return DatabaseStartup.EXIT_OK;
    }

    /// <summary>
    /// Links the owner's own Discord account, so the hotel's Discord sign-in is them and not a new
    /// player. Asked for when their name was and they have none. False when the account given as an
    /// option could not be linked.
    /// </summary>
    private static async Task<bool> LinkDiscordAsync(
        IServiceProvider services,
        HotelOwnerResult owner,
        SetupCommandOptions options,
        SetupConsole console,
        CancellationToken ct
    )
    {
        var accounts = services.GetRequiredService<AdminSiteAccounts>();
        var id = options.Discord;

        if (id is null)
        {
            if (
                options.Owner is not null
                || await accounts.HasDiscordAsync(owner.Player, ct).ConfigureAwait(false)
            )
                return true;

            console.Say();
            console.Say(
                $"Will you sign in to the hotel with Discord? Type your Discord user ID to link it to {owner.Name}."
            );
            console.Say(AdminSiteAccounts.DISCORD_ID_HELP);
            console.Say("Press Enter to leave it out.");
            id = console.Ask();
        }

        while (id.Length > 0)
        {
            var refused = await accounts
                .LinkDiscordAsync(owner.Player, id, ct)
                .ConfigureAwait(false);

            if (refused is null)
            {
                console.Say();
                console.Say(
                    $"Linked your Discord account: signing in to the hotel with it is signing in as {owner.Name}."
                );

                return true;
            }

            console.Say(refused);

            // An answer is asked for again; an option has nobody to ask.
            if (options.Discord is not null)
                return false;

            id = console.Ask();
        }

        return true;
    }

    /// <summary>
    /// The owner's ways in, for one who has none yet: a login link for a player who was never in the
    /// hotel, and a link to make a passkey for the admin panel for one without a passkey. One who has
    /// them keeps them as they are.
    /// </summary>
    private static async Task HandOverAsync(
        IServiceProvider services,
        HotelOwnerResult owner,
        SetupConsole console,
        CancellationToken ct
    )
    {
        var admin = services.GetRequiredService<IOptions<AdminConfig>>().Value;
        var links = 0;

        if (!owner.HasLoggedIn)
        {
            // On a developer's machine the client is opened over and over, so there it is kept.
            var reusable = services.GetRequiredService<IHostEnvironment>().IsDevelopment();
            var ticket = await services
                .GetRequiredService<ILoginTicketService>()
                .IssueAsync(
                    owner.Player,
                    reusable ? null : TimeSpan.FromHours(admin.SetupLinkHours),
                    reusable,
                    string.Empty,
                    ct
                )
                .ConfigureAwait(false);
            var web = services.GetRequiredService<IOptions<WebConfig>>().Value;
            var client = new[] { web.ClientUrl, admin.ClientLoginUrl }.FirstOrDefault(x =>
                x.Contains(TICKET, StringComparison.Ordinal)
            );

            console.Say();
            console.Say(
                $"To play, open the client with this ({(ticket.ExpiresAtUtc is { } until ? Once(until) : "it works every time")}):"
            );
            console.Say(
                client is null
                    ? $"  <the client's address>?sso={ticket.Ticket}"
                    : $"  {client.Replace(TICKET, ticket.Ticket, StringComparison.Ordinal)}"
            );
            links++;
        }

        if (!await HasPasskeyAsync(services, owner, ct).ConfigureAwait(false))
        {
            var link = await services
                .GetRequiredService<AdminSetupLinks>()
                .CreateAsync(owner.Player, ct)
                .ConfigureAwait(false);

            console.Say();
            console.Say(
                $"To run the hotel, make your passkey for the admin panel ({Once(link.ExpiresAtUtc)}):"
            );
            console.Say($"  {admin.SetupLinkUrl(link.Token)}");

            if (!admin.Enabled)
                console.Say("  The panel is off: turn on Turbo:Admin:Enabled before you open it.");

            links++;
        }

        if (links == 0)
            return;

        console.Say();
        console.Say($"Whoever opens these is {owner.Name}, so keep them to yourself.");
    }

    private static async Task<bool> HasPasskeyAsync(
        IServiceProvider services,
        HotelOwnerResult owner,
        CancellationToken ct
    )
    {
        var db = await services
            .GetRequiredService<IDbContextFactory<TurboDbContext>>()
            .CreateDbContextAsync(ct)
            .ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        return await db
            .AdminPasskeys.AnyAsync(x => x.PlayerEntityId == owner.Player.Value, ct)
            .ConfigureAwait(false);
    }

    private static string Once(DateTime untilUtc) =>
        $"it works once, until {untilUtc.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture)}";
}

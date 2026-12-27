using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Orleans;
using Turbo.Achievements;
using Turbo.Commands;
using Turbo.Plugins;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Commands;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Plugins;
using Turbo.Primitives.Texts;

namespace Turbo.Main.Console;

public class ConsoleCommandService(IServiceProvider services)
{
    private readonly IServiceProvider _services = services;
    private readonly CancellationTokenSource _cts = new();

    private Task? _loopTask;

    public bool IsRunning => _loopTask is { IsCompleted: false };

    public void Enable()
    {
        System.Console.WriteLine("Console command service started. Type 'help' for commands.");

        if (IsRunning)
            throw new InvalidOperationException("Already running.");

        _loopTask = Task.Run(() => LoopAsync(_cts.Token));
    }

    public async Task DisableAsync()
    {
        if (!IsRunning)
            return;

        await _cts.CancelAsync().ConfigureAwait(false);

        if (_loopTask is not null)
#pragma warning disable VSTHRD003
            await _loopTask.ConfigureAwait(false);
#pragma warning restore VSTHRD003

        _cts.Dispose();
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var input = await Task.Run(System.Console.ReadLine, ct).ConfigureAwait(false);

            // End of input: running as a daemon with no terminal attached. Reading again would
            // return null at once and spin.
            if (input is null)
                return;

            if (string.IsNullOrWhiteSpace(input))
                continue;

            await HandleCommandAsync(input, ct).ConfigureAwait(false);
        }
    }

    private async Task HandleCommandAsync(string input, CancellationToken ct)
    {
        var parts = input.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var cmd = parts[0].ToLowerInvariant();
        var args = parts.Skip(1).ToArray();

        switch (cmd)
        {
            case "achievement":
                try
                {
                    await new AchievementConsoleCommand(
                        _services.GetRequiredService<IAchievementCatalog>(),
                        _services.GetRequiredService<IAchievementPackRegistry>(),
                        _services.GetRequiredService<AchievementSync>()
                    )
                        .RunAsync(args, ct)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    System.Console.WriteLine($"Achievement command failed: {ex.Message}");
                }
                break;
            case "help":
                System.Console.WriteLine(
                    "Available commands: help, quit, reload-plugins, reload-plugin <key>, perm (perm help for usage), achievement (run it with no arguments for usage), and any operator chat command by name, such as ban, alert or status"
                );
                var registry = _services.GetRequiredService<ICommandRegistryProvider>().Current;
                var commands = (
                    args.Length == 0 ? registry.Commands.Where(x => x.IsOperator)
                    : registry.TryFind(args[0].TrimStart(':'), out var selected)
                    && selected.IsOperator
                        ? [selected]
                    : Array.Empty<CommandDescriptor>()
                ).ToList();
                var texts = await _services
                    .GetRequiredService<IHotelTextProvider>()
                    .GetTextsAsync(CommandHelp.DescriptionKeys(commands), ct)
                    .ConfigureAwait(false);
                foreach (var command in commands)
                foreach (
                    var line in CommandHelp.Describe(
                        registry,
                        command,
                        _ => true,
                        texts,
                        details: args.Length > 0
                    )
                )
                    System.Console.WriteLine(line.TrimStart(':'));
                break;

            case "quit":
            case "exit":
                System.Console.WriteLine("Shutting down...");
                Environment.Exit(0);
                break;

            case "reload-plugins":
                try
                {
                    var pluginMgr = _services.GetRequiredService<PluginManager>();
                    await pluginMgr.LoadAllAsync(true, ct).ConfigureAwait(false);
                    System.Console.WriteLine("Plugins reloaded.");

                    if (pluginMgr.WaitingForRestart is { Count: > 0 } waiting)
                        System.Console.WriteLine(
                            $"These start when the server restarts: {string.Join(", ", waiting)}."
                        );
                }
                catch (Exception ex)
                {
                    System.Console.WriteLine($"Reload failed: {ex.Message}");
                }
                break;

            case "reload-plugin":
            {
                if (args.Length == 0)
                {
                    System.Console.WriteLine("Usage: reload-plugin <key>");
                    break;
                }

                try
                {
                    var result = await _services
                        .GetRequiredService<IPluginAdministration>()
                        .ReloadAsync(args[0], ct)
                        .ConfigureAwait(false);

                    System.Console.WriteLine(
                        result?.Message ?? $"No plugin has the key '{args[0]}'."
                    );
                }
                catch (Exception ex)
                {
                    System.Console.WriteLine($"Reload failed for '{args[0]}': {ex.Message}");
                }
                break;
            }

            case "perm"
                when args.Length == 0
                    || !args[0].Equals("check", StringComparison.OrdinalIgnoreCase):
                await new PermissionConsoleCommand(
                    _services.GetRequiredService<IGrainFactory>(),
                    _services.GetRequiredService<IPermissionRegistryProvider>(),
                    _services.GetRequiredService<TimeProvider>()
                )
                    .RunAsync(args, ct)
                    .ConfigureAwait(false);
                break;

            default:
                // Anything else is an operator command by its chat name, with or without the
                // colon: `ban Alice 7d spam`. The console holds every node.
                if (
                    !await _services
                        .GetRequiredService<IOperatorCommandRunner>()
                        .TryRunLineAsync(input, new ConsoleOperatorExecutor(), ct)
                        .ConfigureAwait(false)
                )
                    System.Console.WriteLine($"Unknown command: {cmd}");
                break;
        }
    }
}

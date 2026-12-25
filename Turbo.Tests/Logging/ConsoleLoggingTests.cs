using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;
using Turbo.Logging.Extensions;
using Turbo.Main.Settings;
using Turbo.Primitives.Logging;
using Xunit;

namespace Turbo.Tests.Logging;

/// <summary>
/// The server's console is set up by .NET's own <c>Logging</c> section: which entries are written by
/// <c>Logging:LogLevel</c>, and how a line looks by <c>Logging:Console:FormatterOptions</c>. Both
/// are bound by the host and by <c>AddConsoleFormatter</c>, with no call of Turbo's own, so these
/// fail if that ever stops being enough.
/// </summary>
public sealed class ConsoleLoggingTests
{
    private const string OPTIONS = "Logging:Console:FormatterOptions";

    [Fact]
    public void The_standard_formatter_section_shapes_the_line()
    {
        using var host = Build(
            ($"{OPTIONS}:TimestampFormat", "'now'"),
            ($"{OPTIONS}:UseAnsiColor", "false"),
            ($"{OPTIONS}:TrimCategoryDepth", "2")
        );

        Line(host, "Turbo.Rooms.Grains.RoomGrain", "Room loaded")
            .Should()
            .MatchRegex(@"^\[now\] Grains\.RoomGrain +: Room loaded$");
    }

    [Fact]
    public void Levels_come_from_the_logging_section()
    {
        using var host = Build(
            ("Logging:LogLevel:Turbo", "Warning"),
            ("Logging:LogLevel:Turbo.Rooms", "Debug")
        );
        var loggers = host.Services.GetRequiredService<ILoggerFactory>();

        loggers.CreateLogger("Turbo.Players").LogInformation("below its level");
        loggers.CreateLogger("Turbo.Players").LogWarning("at its level");
        loggers.CreateLogger("Turbo.Rooms").LogDebug("lowered for its category");

        host.Services.GetRequiredService<IServerLog>()
            .Recent(10, LogLevel.Trace)
            .Select(x => x.Message)
            .Should()
            .Equal("lowered for its category", "at its level");
    }

    [Fact]
    public void The_shipped_options_are_settings_the_panel_lists()
    {
        var builder = Host.CreateApplicationBuilder();

        builder.Services.AddTurboLogging(builder);

        var listed = ServerSettingRegistry
            .From(builder.Services)
            .Sections.SelectMany(x => x.Settings)
            .Select(x => x.Path);
        var file = Path.Combine(
            AppContext.BaseDirectory,
            "..",
            "..",
            "..",
            "..",
            "appsettings.json"
        );
        var shipped = JsonNode.Parse(File.ReadAllText(file))!["Logging"]!["Console"]![
            "FormatterOptions"
        ]!
            .AsObject()
            .Select(x => $"{OPTIONS}:{x.Key}")
            .ToList();

        shipped.Should().NotBeEmpty();
        listed.Should().Contain(shipped);
    }

    private static IHost Build(params (string Key, string Value)[] settings)
    {
        var builder = Host.CreateApplicationBuilder();

        builder.Configuration.AddInMemoryCollection(
            settings.Select(x => KeyValuePair.Create(x.Key, (string?)x.Value))
        );
        builder.Services.AddTurboLogging(builder);

        return builder.Build();
    }

    /// <summary>What the console is given for an entry, without the line's end.</summary>
    private static string Line(IHost host, string category, string message)
    {
        var writer = new StringWriter();

        host.Services.GetServices<ConsoleFormatter>()
            .Single(x => x.Name == "turbo")
            .Write(
                new LogEntry<string>(
                    LogLevel.Information,
                    category,
                    default,
                    message,
                    null,
                    (state, _) => state
                ),
                null,
                writer
            );

        return writer.ToString().TrimEnd('\r', '\n');
    }
}

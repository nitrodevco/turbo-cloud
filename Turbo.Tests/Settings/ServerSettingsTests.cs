using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Turbo.Admin.Configuration;
using Turbo.Database.Entities.Settings;
using Turbo.Main.Settings;
using Turbo.Primitives.Players;
using Turbo.Primitives.Settings;
using Turbo.Primitives.Settings.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Settings;

/// <summary>
/// The server's settings in the admin panel: every option of every registered config class, with
/// where its value comes from; overrides above appsettings.json that apply after a restart; the
/// environment above them all; secrets replaced but never read back.
/// </summary>
public sealed class ServerSettingsTests : IDisposable
{
    private const string APP_SETTINGS = """
        {
            "Test": {
                "Hotel": {
                    "MaxUsers": 50,
                    "Layouts": [ "a", "b", "c", "d", "e" ],
                    "Prices": { "chair": 5, "lamp": 3 },
                    "ApiKey": "from-the-file"
                }
            }
        }
        """;

    private const string MAX_USERS_POSITIVE = "Test:Hotel:MaxUsers must be positive.";
    private const string A_LAYOUT = "Test:Hotel:Layouts needs a layout.";

    private static readonly PlayerId STAFF = new(7);

    private readonly SqliteDb _db = new();
    private readonly List<SettingsHarness> _harnesses = [];
    private readonly List<string> _variables = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        foreach (var name in _variables)
            Environment.SetEnvironmentVariable(name, null);

        foreach (var harness in _harnesses)
            harness.Dispose();

        _db.Dispose();
    }

    [Fact]
    public void every_setting_is_listed_with_its_default_its_value_and_where_that_comes_from()
    {
        var settings = Harness().Settings;

        var maxUsers = settings.Get("Test:Hotel:MaxUsers")!;
        var name = settings.Get("test:hotel:name")!;

        maxUsers.Kind.Should().Be("integer");
        maxUsers.Default.Should().Be("25");
        maxUsers.Value.Should().Be("50");
        maxUsers.Source.Should().Be(ServerSettingSource.AppSettings);
        maxUsers.SourceName.Should().Be("appsettings.json");
        name.Value.Should().Be("\"Turbo\"");
        name.Source.Should().Be(ServerSettingSource.Default);
        name.Summary.Should().Be("What the hotel is called, as players see it.");
        settings.Get("Test:Hotel:Mode")!.Options.Should().Equal("Normal", "Maintenance");
        settings.Get("Test:Hotel:Links:Site")!.Value.Should().Be("\"https://hotel.example\"");
        settings.Get("Test:Hotel:Layouts")!.Kind.Should().Be("list");
        // The file's list is the whole list, not added to the one the class starts with.
        settings.Get("Test:Hotel:Layouts")!.Value.Should().Be("""["a","b","c","d","e"]""");
        settings.Get("Test:Hotel:Layouts")!.Default.Should().Be("""["default"]""");
        settings.Get("Test:Hotel:Prices")!.Kind.Should().Be("map");
        settings.Get("Test:Hotel:IsNamed").Should().BeNull();
    }

    [Fact]
    public async Task an_override_wins_over_the_file_and_applies_after_a_restart()
    {
        var harness = Harness();

        harness.Running<TestHotelConfig>().MaxUsers.Should().Be(50);

        var saved = await harness.Settings.SaveAsync("Test:Hotel:MaxUsers", "80", STAFF, Ct);

        saved.Value.Should().Be("80");
        saved.Running.Should().Be("50");
        saved.PendingRestart.Should().BeTrue();
        saved.Source.Should().Be(ServerSettingSource.Panel);
        harness.Running<TestHotelConfig>().MaxUsers.Should().Be(50);

        var restarted = Restart(harness);

        restarted.Running<TestHotelConfig>().MaxUsers.Should().Be(80);
        restarted.Settings.Get("Test:Hotel:MaxUsers")!.PendingRestart.Should().BeFalse();
    }

    [Fact]
    public async Task a_live_setting_applies_at_once_and_never_waits_on_a_restart()
    {
        var harness = Harness();

        harness.Settings.Get("Test:Hotel:GreetingSeconds")!.Live.Should().BeTrue();
        harness.Settings.Get("Test:Hotel:MaxUsers")!.Live.Should().BeFalse();
        harness.Live<TestHotelConfig>().GreetingSeconds.Should().Be(2);

        var saved = await harness.Settings.SaveAsync("Test:Hotel:GreetingSeconds", "9", STAFF, Ct);

        saved.Value.Should().Be("9");
        saved.Running.Should().Be("9");
        saved.PendingRestart.Should().BeFalse();
        harness.Live<TestHotelConfig>().GreetingSeconds.Should().Be(9);

        await harness.Settings.ResetAsync("Test:Hotel:GreetingSeconds", STAFF, Ct);

        harness.Live<TestHotelConfig>().GreetingSeconds.Should().Be(2);
        harness.Settings.Get("Test:Hotel:GreetingSeconds")!.PendingRestart.Should().BeFalse();
    }

    [Fact]
    public void the_restart_countdown_and_countdown_notice_settings_apply_at_once_the_other_operations_ones_after_a_restart()
    {
        var harness = Harness("{}", (services, configuration) =>
            services.Configure<Turbo.Operations.Configuration.OperationsConfig>(
                configuration.GetSection(
                    Turbo.Operations.Configuration.OperationsConfig.SECTION_NAME
                )
            )
        );

        harness
            .Settings.List()
            .Where(x => x.Live)
            .Select(x => x.Path)
            .Should()
            .BeEquivalentTo([
                "Turbo:Operations:CountdownReminderMinutes",
                "Turbo:Operations:DefaultShutdownMinutes",
                "Turbo:Operations:MaintenanceExpectedMinutes",
                "Turbo:Operations:MaxCountdownMinutes",
                "Turbo:Operations:RestartExitCode",
                .. new[] { "RestartNotice", "ShutdownNotice", "MaintenanceNotice" }.SelectMany(
                    notice =>
                        new[]
                        {
                            "Enabled",
                            "PostAtMinutes",
                            "DefaultLink",
                            "Dismissible",
                            "Image",
                            "Color",
                        }.Select(x => $"Turbo:Operations:{notice}:{x}")
                ),
            ]);
    }

    [Fact]
    public async Task a_list_or_map_is_overridden_whole_not_merged_with_the_files()
    {
        var harness = Harness();

        // The class starts the list with "default"; the file's five items are replaced.
        await harness.Settings.SaveAsync(
            "Test:Hotel:Layouts",
            """["default", "x", "y"]""",
            STAFF,
            Ct
        );
        await harness.Settings.SaveAsync("Test:Hotel:Prices", """{ "sofa": 9 }""", STAFF, Ct);

        harness.Settings.Get("Test:Hotel:Layouts")!.Value.Should().Be("""["default","x","y"]""");

        var bound = Restart(harness).Running<TestHotelConfig>();

        bound.Layouts.Should().Equal("default", "x", "y");
        bound.Prices.Should().BeEquivalentTo(new Dictionary<string, int> { ["sofa"] = 9 });
    }

    [Fact]
    public async Task a_saved_list_is_the_whole_list_without_the_items_its_class_starts_with()
    {
        var harness = Harness();

        // The class starts the list with "default": a list saved without it runs without it.
        var saved = await harness.Settings.SaveAsync("Test:Hotel:Layouts", """["x"]""", STAFF, Ct);

        saved.Value.Should().Be("""["x"]""");

        var restarted = Restart(harness);

        restarted.Running<TestHotelConfig>().Layouts.Should().Equal("x");
        restarted.Settings.Get("Test:Hotel:Layouts")!.Value.Should().Be("""["x"]""");

        // And one saved empty is empty, over the file's five and the class's one.
        await restarted.Settings.SaveAsync("Test:Hotel:Layouts", "[]", STAFF, Ct);

        var emptied = Restart(restarted);

        emptied.Running<TestHotelConfig>().Layouts.Should().BeEmpty();
        emptied.Settings.Get("Test:Hotel:Layouts")!.Source.Should().Be(ServerSettingSource.Panel);
    }

    [Fact]
    public async Task every_kind_of_value_survives_the_trip_through_the_configuration()
    {
        var harness = Harness();

        await harness.Settings.SaveAsync("Test:Hotel:Name", "\"Habbo's\"", STAFF, Ct);
        await harness.Settings.SaveAsync("Test:Hotel:Ratio", "0.25", STAFF, Ct);
        await harness.Settings.SaveAsync("Test:Hotel:Open", "false", STAFF, Ct);
        await harness.Settings.SaveAsync("Test:Hotel:Mode", "\"Maintenance\"", STAFF, Ct);
        await harness.Settings.SaveAsync("Test:Hotel:Timeout", "\"00:00:30\"", STAFF, Ct);
        await harness.Settings.SaveAsync(
            "Test:Hotel:Links:Site",
            "\"https://other.example\"",
            STAFF,
            Ct
        );

        var bound = Restart(harness).Running<TestHotelConfig>();

        bound.Name.Should().Be("Habbo's");
        bound.Ratio.Should().Be(0.25);
        bound.Open.Should().BeFalse();
        bound.Mode.Should().Be(TestHotelMode.Maintenance);
        bound.Timeout.Should().Be(TimeSpan.FromSeconds(30));
        bound.Links.Site.Should().Be("https://other.example");
    }

    [Theory]
    [InlineData("Test:Hotel:MaxUsers", "\"many\"")]
    [InlineData("Test:Hotel:MaxUsers", "not json")]
    [InlineData("Test:Hotel:Mode", "\"Closed\"")]
    [InlineData("Test:Hotel:Open", "null")]
    [InlineData("Test:Hotel:Nothing", "1")]
    [InlineData("Test:Hotel:Port", "4000")]
    public async Task a_value_of_the_wrong_kind_an_unknown_setting_and_a_startup_one_are_refused(
        string path,
        string value
    )
    {
        var settings = Harness().Settings;

        var save = () => settings.SaveAsync(path, value, STAFF, Ct);

        await save.Should().ThrowAsync<ArgumentException>();
        (await settings.HistoryAsync(0, Ct)).Total.Should().Be(0);
    }

    [Fact]
    public async Task the_environment_wins_over_the_panel_which_says_what_sets_it_and_cant_change_it()
    {
        var harness = Harness();

        SetVariable($"{harness.EnvironmentPrefix}Test__Hotel__MaxUsers", "120");

        var restarted = Restart(harness);
        var maxUsers = restarted.Settings.Get("Test:Hotel:MaxUsers")!;

        maxUsers.Value.Should().Be("120");
        maxUsers.Source.Should().Be(ServerSettingSource.Environment);
        maxUsers.SourceName.Should().Be($"{harness.EnvironmentPrefix}Test__Hotel__MaxUsers");

        var save = () => restarted.Settings.SaveAsync("Test:Hotel:MaxUsers", "80", STAFF, Ct);

        await save.Should().ThrowAsync<ArgumentException>().WithMessage("*can't override*");
    }

    [Fact]
    public async Task an_override_saved_before_the_environment_set_the_setting_still_loses_to_it()
    {
        var harness = Harness();

        await harness.Settings.SaveAsync("Test:Hotel:MaxUsers", "80", STAFF, Ct);
        SetVariable($"{harness.EnvironmentPrefix}Test__Hotel__MaxUsers", "120");

        Restart(harness).Running<TestHotelConfig>().MaxUsers.Should().Be(120);
    }

    [Fact]
    public async Task a_secret_is_replaced_but_never_read_back_nor_kept_in_the_history()
    {
        var harness = Harness();
        var secret = harness.Settings.Get("Test:Hotel:ApiKey")!;

        secret.Secret.Should().BeTrue();
        secret.IsSet.Should().BeTrue();
        secret.Value.Should().BeNull();
        secret.Default.Should().BeNull();
        harness.Settings.GetValue("Test:Hotel:ApiKey").Should().BeNull();

        var saved = await harness.Settings.SaveAsync("Test:Hotel:ApiKey", "\"new-key\"", STAFF, Ct);

        saved.Value.Should().BeNull();
        saved.Running.Should().BeNull();
        saved.PendingRestart.Should().BeTrue();
        Restart(harness).Running<TestHotelConfig>().ApiKey.Should().Be("new-key");

        var change = (await harness.Settings.HistoryAsync(0, Ct))
            .Items.Should()
            .ContainSingle()
            .Which;

        change.Secret.Should().BeTrue();
        change.Before.Should().BeNull();
        change.After.Should().BeNull();
    }

    [Fact]
    public async Task putting_a_setting_back_lets_the_files_value_apply_and_both_changes_are_kept()
    {
        var harness = Harness();
        var before = harness.Settings.Version;

        await harness.Settings.SaveAsync("Test:Hotel:MaxUsers", "80", STAFF, Ct);

        harness.Settings.Version.Should().BeGreaterThan(before);
        (await harness.Settings.ResetAsync("Test:Hotel:MaxUsers", STAFF, Ct)).Should().BeTrue();
        (await harness.Settings.ResetAsync("Test:Hotel:MaxUsers", STAFF, Ct)).Should().BeFalse();

        var setting = harness.Settings.Get("Test:Hotel:MaxUsers")!;

        setting.Value.Should().Be("50");
        setting.Source.Should().Be(ServerSettingSource.AppSettings);

        var history = await harness.Settings.HistoryAsync(0, Ct);

        history.Items.Select(x => (x.Before, x.After)).Should().Equal(("80", null), (null, "80"));
        history.Items.Should().OnlyContain(x => x.PlayerId == STAFF.Value);
    }

    [Fact]
    public void the_panel_stands_on_its_own_address_and_the_database_so_those_are_startup_settings()
    {
        var harness = Harness("{}", (services, configuration) =>
        {
            services.Configure<AdminConfig>(configuration.GetSection(AdminConfig.SECTION_NAME));
            services.Configure<Turbo.WebApi.Configuration.WebApiConfig>(
                configuration.GetSection(Turbo.WebApi.Configuration.WebApiConfig.SECTION_NAME)
            );
            services.Configure<Turbo.Database.Configuration.DatabaseConfig>(
                configuration.GetSection(Turbo.Database.Configuration.DatabaseConfig.SECTION_NAME)
            );
        });
        var settings = harness.Settings;

        settings.Get("Turbo:WebApi:Url")!.Startup.Should().BeTrue();
        settings.Get("Turbo:Admin:PanelUrl")!.Startup.Should().BeTrue();
        settings.Get("Turbo:Admin:SessionHours")!.Startup.Should().BeFalse();
        settings.Get("Turbo:Admin:CatalogLayouts")!.Kind.Should().Be("list");
        settings.Get("Turbo:Database:Migrate")!.Startup.Should().BeTrue();
        settings.Get("Turbo:Database:ConnectionString")!.Secret.Should().BeTrue();
    }

    /// <summary>
    /// The camera's renderer is a command the server runs and the plugin folder is code it loads:
    /// whoever could name either in the panel had the server.
    /// </summary>
    [Fact]
    public void a_setting_that_names_a_program_a_file_or_a_folder_is_changed_on_the_server_only()
    {
        string[] endings = ["Command", "Script", "File", "Folder", "Path", "Paths", "Directory"];

        var named = WholeCollectionBindingTests
            .Classes()
            .SelectMany(type =>
                type.GetProperties()
                    .Where(x =>
                        x.SetMethod is not null
                        && (x.PropertyType == typeof(string) || x.PropertyType == typeof(string[]))
                        && endings.Any(end => x.Name.EndsWith(end, StringComparison.Ordinal))
                    )
                    .Select(x =>
                        (
                            Name: $"{type.Name}.{x.Name}",
                            Startup: x.IsDefined(typeof(StartupSettingAttribute), false)
                                || type.IsDefined(typeof(StartupSettingAttribute), false)
                        )
                    )
            )
            .ToList();

        named
            .Select(x => x.Name)
            .Should()
            .Contain(["CameraConfig.RendererCommand", "PluginConfig.PluginFolderPath"]);
        named.Where(x => !x.Startup).Select(x => x.Name).Should().BeEmpty();
    }

    [Fact]
    public async Task an_override_from_before_its_setting_was_the_servers_own_can_be_put_back()
    {
        var harness = Harness();
        _db.Insert(new ServerSettingEntity { Path = "Test:Hotel:Port", Value = "4000" });
        var restarted = Restart(harness);

        restarted.Settings.Get("Test:Hotel:Port")!.Source.Should().Be(ServerSettingSource.Panel);

        var save = () => restarted.Settings.SaveAsync("Test:Hotel:Port", "5000", STAFF, Ct);

        await save.Should().ThrowAsync<ArgumentException>();
        (await restarted.Settings.ResetAsync("Test:Hotel:Port", STAFF, Ct)).Should().BeTrue();
        restarted.Settings.Get("Test:Hotel:Port")!.Value.Should().Be("3000");
    }

    [Fact]
    public async Task the_clients_pages_apply_at_once_so_a_saved_preview_page_waits_on_no_restart()
    {
        var harness = Harness("{}", (services, configuration) =>
            services.Configure<AdminConfig>(configuration.GetSection(AdminConfig.SECTION_NAME))
        );

        harness.Settings.Get("Turbo:Admin:ClientPreviewUrl")!.Live.Should().BeTrue();
        harness.Settings.Get("Turbo:Admin:ClientLoginUrl")!.Live.Should().BeTrue();
        harness.Settings.Get("Turbo:Admin:SessionHours")!.Live.Should().BeFalse();

        var saved = await harness.Settings.SaveAsync(
            "Turbo:Admin:ClientPreviewUrl",
            "\"https://hotel.example/client\"",
            STAFF,
            Ct
        );

        saved.PendingRestart.Should().BeFalse();
        harness.Live<AdminConfig>().ClientPreviewUrl.Should().Be("https://hotel.example/client");
    }

    [Fact]
    public void overrides_the_server_could_not_read_as_it_started_are_logged()
    {
        var configuration = new ConfigurationManager();

        ServerSettingsConfiguration.AddTo(configuration, () =>
            new ServerSettingsLoad([], "The panel's settings couldn't be read: no database")
        );

        var log = new CapturingLogger<ServerSettingsService>();
        using var services = new ServiceCollection().BuildServiceProvider();
        using var settings = new ServerSettingsService(
            configuration,
            services,
            _db,
            ServerSettingRegistry.From(new ServiceCollection()),
            Microsoft.Extensions.Options.Options.Create(new ServerSettingsConfig()),
            log
        );

        log.AtLeast(Microsoft.Extensions.Logging.LogLevel.Warning)
            .Should()
            .ContainSingle(x => x.Message.Contains("no database"));
    }

    [Fact]
    public async Task overrides_the_server_could_not_read_as_it_started_are_said_until_it_restarts()
    {
        var reads = 0;
        var configuration = new ConfigurationManager();

        ServerSettingsConfiguration.AddTo(configuration, () =>
            reads++ == 0
                ? new ServerSettingsLoad([], "The panel's settings couldn't be read: no database")
                : ServerSettingsLoad.NONE
        );

        var services = new ServiceCollection();

        services.Configure<TestHotelConfig>(configuration.GetSection(TestHotelConfig.SECTION_NAME));

        using var provider = services.BuildServiceProvider();
        using var settings = new ServerSettingsService(
            configuration,
            provider,
            _db,
            ServerSettingRegistry.From(services),
            Microsoft.Extensions.Options.Options.Create(new ServerSettingsConfig()),
            new CapturingLogger<ServerSettingsService>()
        );

        settings.StartupLoadError.Should().Contain("no database");

        // Read again as one is saved, and read this time: what started without them still runs.
        await settings.SaveAsync("Test:Hotel:MaxUsers", "60", STAFF, Ct);

        reads.Should().Be(2);
        settings.StartupLoadError.Should().Contain("no database");
        Harness().Settings.StartupLoadError.Should().BeNull();
    }

    [Theory]
    [InlineData("\"\\\"Habbo\\\"\"", "\"Habbo\"")]
    [InlineData("\"'Habbo'\"", "\"Habbo\"")]
    [InlineData("\"\\\"\\\"\"", "\"\"")]
    [InlineData("\"Habbo's\"", "\"Habbo's\"")]
    [InlineData("\"\\\"Habbo'\"", "\"\\\"Habbo'\"")]
    [InlineData("\"say \\\"hi\\\"\"", "\"say \\\"hi\\\"\"")]
    public async Task quotes_typed_around_a_text_setting_are_taken_off_as_it_is_saved(
        string typed,
        string saved
    )
    {
        var harness = Harness();

        (await harness.Settings.SaveAsync("Test:Hotel:Name", typed, STAFF, Ct))
            .Value.Should()
            .Be(saved);
        Restart(harness)
            .Running<TestHotelConfig>()
            .Name.Should()
            .Be(JsonSerializer.Deserialize<string>(saved));
    }

    [Theory]
    [InlineData("\"https://other.example/\"", "https://other.example/")]
    [InlineData("\"\\\"https://other.example/\\\"\"", "https://other.example/")]
    [InlineData("\"http://localhost:3000/client/\"", "http://localhost:3000/client/")]
    [InlineData(
        "\"https://images.{domain}/c_images/{name}.png?v=%revision%\"",
        "https://images.{domain}/c_images/{name}.png?v=%revision%"
    )]
    [InlineData("\"\"", "")]
    public async Task a_web_address_setting_takes_a_whole_address_or_nothing(
        string typed,
        string saved
    )
    {
        var harness = Harness();

        harness.Settings.Get("Test:Hotel:Links:Site")!.Url.Should().BeTrue();
        harness.Settings.Get("Test:Hotel:Name")!.Url.Should().BeFalse();

        await harness.Settings.SaveAsync("Test:Hotel:Links:Site", typed, STAFF, Ct);

        Restart(harness).Running<TestHotelConfig>().Links.Site.Should().Be(saved);
    }

    [Theory]
    [InlineData("\"other.example\"")]
    [InlineData("\"/client/\"")]
    [InlineData("\"https:/other.example\"")]
    [InlineData("\"ftp://other.example/\"")]
    [InlineData("\"https://other example/\"")]
    [InlineData("\"https://other.example/ \"")]
    [InlineData("\"\\\"https://other.example/\"")]
    public async Task a_web_address_setting_refuses_anything_else_and_says_why(string typed)
    {
        var settings = Harness().Settings;

        var save = () => settings.SaveAsync("Test:Hotel:Links:Site", typed, STAFF, Ct);

        (await save.Should().ThrowAsync<ArgumentException>())
            .Which.Message.Should()
            .Contain("isn't a web address");
        settings.Get("Test:Hotel:Links:Site")!.Value.Should().Be("\"https://hotel.example\"");
        (await settings.HistoryAsync(0, Ct)).Total.Should().Be(0);
    }

    [Fact]
    public async Task a_setting_its_module_fills_in_as_it_starts_waits_on_a_restart_only_when_changed()
    {
        // Turbo:Habbicons:Collections, left empty, runs with Habbo's collections: a restart
        // changes nothing, so the page must not say one is waiting.
        Action<IServiceCollection, IConfiguration> register = (services, configuration) =>
            services
                .AddOptions<FilledInConfig>()
                .Bind(configuration.GetSection(FilledInConfig.SECTION_NAME))
                .PostConfigure(x =>
                {
                    if (x.Names.Count == 0)
                        x.Names = ["habbo"];
                });
        var harness = Harness("{}", register);

        harness.Running<FilledInConfig>().Names.Should().Equal("habbo");
        harness.Settings.Get("Test:Filled:Names")!.PendingRestart.Should().BeFalse();
        harness.Settings.List().Where(x => x.PendingRestart).Should().BeEmpty();

        var saved = await harness.Settings.SaveAsync(
            "Test:Filled:Names",
            """["mine"]""",
            STAFF,
            Ct
        );

        saved.PendingRestart.Should().BeTrue();

        var restarted = Restart(harness);

        restarted.Running<FilledInConfig>().Names.Should().Equal("mine");
        restarted.Settings.Get("Test:Filled:Names")!.PendingRestart.Should().BeFalse();
    }

    [Fact]
    public async Task a_value_its_validators_refuse_is_not_saved_so_a_restart_still_starts()
    {
        // A section validated on start refuses to start on a value its validators reject: the
        // panel refuses to save one, and says what they say.
        var harness = Harness(register: Validated);
        var settings = harness.Settings;

        var zero = () => settings.SaveAsync("Test:Hotel:MaxUsers", "0", STAFF, Ct);
        // Built as the server builds it: the list saved empty is empty, not the file's five.
        var none = () => settings.SaveAsync("Test:Hotel:Layouts", "[]", STAFF, Ct);

        (await zero.Should().ThrowAsync<ArgumentException>())
            .Which.Message.Should()
            .Contain(MAX_USERS_POSITIVE);
        (await none.Should().ThrowAsync<ArgumentException>())
            .Which.Message.Should()
            .Contain(A_LAYOUT);
        settings.Get("Test:Hotel:MaxUsers")!.Value.Should().Be("50");
        settings.Get("Test:Hotel:Layouts")!.Source.Should().Be(ServerSettingSource.AppSettings);
        (await settings.HistoryAsync(0, Ct)).Total.Should().Be(0);
        Restart(harness).Running<TestHotelConfig>().MaxUsers.Should().Be(50);

        // A value they take is saved as ever.
        await settings.SaveAsync("Test:Hotel:MaxUsers", "80", STAFF, Ct);

        Restart(harness).Running<TestHotelConfig>().MaxUsers.Should().Be(80);
    }

    [Fact]
    public async Task putting_back_a_setting_over_a_files_value_its_validators_refuse_is_refused()
    {
        // The file's value fails; the panel's lets the server start.
        var harness = Harness("""{ "Test": { "Hotel": { "MaxUsers": 0 } } }""", Validated);

        await harness.Settings.SaveAsync("Test:Hotel:MaxUsers", "80", STAFF, Ct);

        var reset = () => harness.Settings.ResetAsync("Test:Hotel:MaxUsers", STAFF, Ct);

        (await reset.Should().ThrowAsync<ArgumentException>())
            .Which.Message.Should()
            .Contain(MAX_USERS_POSITIVE);
        harness.Settings.Get("Test:Hotel:MaxUsers")!.Value.Should().Be("80");
        (await harness.Settings.HistoryAsync(0, Ct)).Total.Should().Be(1);
        Restart(harness).Running<TestHotelConfig>().MaxUsers.Should().Be(80);
    }

    [Fact]
    public async Task a_section_that_fails_already_can_be_mended_a_setting_at_a_time()
    {
        // Both fail in the file: mending either leaves the other's failure, which isn't its own.
        var harness = Harness(
            """{ "Test": { "Hotel": { "MaxUsers": 0, "Layouts": [] } } }""",
            Validated
        );

        await harness.Settings.SaveAsync("Test:Hotel:MaxUsers", "80", STAFF, Ct);
        await harness.Settings.SaveAsync("Test:Hotel:Layouts", """["a"]""", STAFF, Ct);

        Restart(harness).Running<TestHotelConfig>().MaxUsers.Should().Be(80);
    }

    private static void Validated(IServiceCollection services, IConfiguration configuration) =>
        services
            .AddOptions<TestHotelConfig>()
            .Bind(configuration.GetSection(TestHotelConfig.SECTION_NAME))
            .Validate(x => x.MaxUsers > 0, MAX_USERS_POSITIVE)
            .Validate(x => x.Layouts.Length > 0, A_LAYOUT)
            .ValidateOnStart();

    private SettingsHarness Harness(
        string appSettings = APP_SETTINGS,
        Action<IServiceCollection, IConfiguration>? register = null
    )
    {
        var harness = new SettingsHarness(
            _db,
            appSettings,
            register
                ?? (
                    (services, configuration) =>
                        services.Configure<TestHotelConfig>(
                            configuration.GetSection(TestHotelConfig.SECTION_NAME)
                        )
                )
        );

        _harnesses.Add(harness);

        return harness;
    }

    private SettingsHarness Restart(SettingsHarness harness)
    {
        var restarted = harness.Restart();

        _harnesses.Add(restarted);

        return restarted;
    }

    private void SetVariable(string name, string value)
    {
        Environment.SetEnvironmentVariable(name, value);
        _variables.Add(name);
    }
}

/// <summary>A section whose module fills in a list left empty as the options are built, as Habbicons do.</summary>
public sealed class FilledInConfig
{
    public const string SECTION_NAME = "Test:Filled";

    public List<string> Names { get; set; } = [];
}

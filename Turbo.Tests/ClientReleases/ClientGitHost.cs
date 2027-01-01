using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Turbo.Gamedata.ClientReleases.Building;
using Turbo.Primitives.ClientReleases.Snapshots;
using Turbo.Tests.Support;
using Turbo.WebApi;

namespace Turbo.Tests.ClientReleases;

/// <summary>
/// A git host on this machine with one repository, the client's, served by git itself
/// (<c>git upload-pack</c>) over the web as GitHub does. A build of it needs no packages: a shell
/// script stands in for <c>corepack</c>, and copies the client the commit holds ready made, and its
/// imager where it has one (<see cref="AddImager"/>).
/// </summary>
internal sealed class ClientGitHost : IWebApiRoutes, IAsyncDisposable
{
    public const string MAIN = "main";

    /// <summary>What the repository's ready made client calls itself, until a build names it by its commit.</summary>
    public const string BUILD = "from-git";

    private readonly string _temp = Directory.CreateTempSubdirectory("turbo-git-").FullName;
    private readonly int _port = TestPorts.Free();
    private readonly WebApiHost _host;

    public ClientGitHost()
    {
        Directory.CreateDirectory(Repository);
        Directory.CreateDirectory(Programs);
        Git("init", "--quiet", $"--initial-branch={MAIN}");
        Push("The first client");

        if (!OperatingSystem.IsWindows())
            File.WriteAllText(
                Path.Combine(Programs, ClientSourceBuild.COREPACK),
                $$"""
                #!/bin/sh
                echo "$*" >> "$HOME/corepack.txt"
                [ "$4" = build ] || exit 0
                if [ "$3" = @nitrodevco/nitro-imager ]; then
                    [ -f broken-imager ] && { echo "main.ts(1,1): that is no imager" >&2; exit 1; }
                    cp -r built-imager packages/nitro-imager/dist
                    exit
                fi
                env > "$HOME/environment.txt"
                [ -f slow ] && { touch "$HOME/slow.txt"; sleep 60; }
                [ -f broken ] && { echo "client.tsx(1,1): that is no client" >&2; exit 1; }
                cp -r built packages/nitro-react/dist
                sed "s/{{BUILD}}/$NITRO_BUILD/" built/client.json > packages/nitro-react/dist/client.json
                """
            );

        foreach (var program in new[] { ClientSourceBuild.COREPACK, "node" })
            MakeProgram(Path.Combine(Programs, program));

        _host = TestWebHost.Build($"http://127.0.0.1:{_port}", this);
    }

    public string Name => "git host";

    public bool Enabled => true;

    public bool Documented => false;

    public string Url => $"http://127.0.0.1:{_port}/hotel/client.git";

    /// <summary>The access token the repository asks for; null while it is public.</summary>
    public string? Token { get; set; }

    /// <summary>The commit the branch <see cref="MAIN"/> is at.</summary>
    public string Head => Git("rev-parse", MAIN).Trim();

    /// <summary>The programs of a server that has git, and the stand-ins for Node.js.</summary>
    public BuildCommands Commands =>
        new(
            [
                Programs,
                .. (Environment.GetEnvironmentVariable("PATH") ?? "").Split(
                    Path.PathSeparator,
                    StringSplitOptions.RemoveEmptyEntries
                ),
            ],
            new Dictionary<string, string>
            {
                ["HOME"] = _temp,
                ["SystemRoot"] = Environment.GetEnvironmentVariable("SystemRoot") ?? "",
                ["TEMP"] = Path.GetTempPath(),
            }
        );

    private string Repository => Path.Combine(_temp, "repository");

    private string Programs => Path.Combine(_temp, "programs");

    public Task StartAsync(CancellationToken ct) => _host.StartAsync(ct);

    public ClientRepositoryEdit Edit(string branch = MAIN, string? token = null) =>
        new()
        {
            Url = Url,
            Branch = branch,
            Token = token,
        };

    /// <summary>Commits what <paramref name="change"/> makes of the client, and gives the commit.</summary>
    public string Push(string title, Action<string>? change = null)
    {
        if (!Directory.Exists(Path.Combine(Repository, "built")))
        {
            Write(Repository, "packages/nitro-react/package.json", "{}");
            Write(Repository, ".gitignore", "dist/");

            foreach (var (path, content) in ClientReleaseHotel.Files(BUILD))
                Write(Repository, $"built/{path}", content);
        }

        change?.Invoke(Repository);
        Git("add", "--all");
        Git("commit", "--quiet", "--allow-empty", "--message", title);

        return Git("rev-parse", "HEAD").Trim();
    }

    /// <summary>An imager in the client's repository, for <see cref="Push"/>.</summary>
    /// <param name="alone">Whether it runs by itself once built, as it does since the hotel builds it.</param>
    public static void AddImager(string repository, bool alone = true)
    {
        var files = new Dictionary<string, string>
        {
            ["packages/nitro-react/public/config/nitro-config.json"] = """{"of":"the client"}""",
            ["packages/nitro-imager/package.json"] = """{"type":"module"}""",
            ["packages/nitro-imager/data/badge-parts.json"] = "{}",
            ["built-imager/main.js"] = "draws()",
        };

        if (alone)
            files["built-imager/node_modules/@napi-rs/canvas/index.js"] = "canvas";

        foreach (var (path, content) in files)
            Write(repository, path, content);
    }

    public void Branch(string name) => Git("branch", name);

    /// <summary><see cref="Push"/> to another branch than <see cref="MAIN"/>.</summary>
    public string PushTo(string branch, string title)
    {
        Git("checkout", "--quiet", branch);

        var commit = Push(title);

        Git("checkout", "--quiet", MAIN);

        return commit;
    }

    /// <summary>What the stand-in for corepack wrote in the home folder; empty before it did.</summary>
    public string Wrote(string file) =>
        Path.Combine(_temp, file) is var path && File.Exists(path) ? File.ReadAllText(path) : "";

    public void AddServices(IServiceCollection services) { }

    public void Map(IEndpointRouteBuilder root)
    {
        root.MapGet("/hotel/client.git/info/refs", async (HttpContext http) =>
        {
            if (!Opens(http))
                return;

            http.Response.ContentType = "application/x-git-upload-pack-advertisement";
            await http.Response.WriteAsync("001e# service=git-upload-pack\n0000");
            await ServeAsync(http, "--advertise-refs");
        });
        root.MapPost("/hotel/client.git/git-upload-pack", async (HttpContext http) =>
        {
            if (!Opens(http))
                return;

            http.Response.ContentType = "application/x-git-upload-pack-result";
            await ServeAsync(http);
        });
    }

    public async ValueTask DisposeAsync()
    {
        await _host.StopAsync(CancellationToken.None);
        DeleteFolder(_temp);
    }

    /// <summary>Deletes a folder git has written in: its objects are read-only, which Windows does not delete.</summary>
    public static void DeleteFolder(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(folder, recursive: true);
    }

    private bool Opens(HttpContext http)
    {
        if (
            Token is null
            || http.Request.Headers.Authorization
                == $"Basic {Convert.ToBase64String(Encoding.UTF8.GetBytes($"x-access-token:{Token}"))}"
        )
            return true;

        http.Response.StatusCode = StatusCodes.Status401Unauthorized;
        http.Response.Headers.WWWAuthenticate = "Basic realm=\"git\"";

        return false;
    }

    private async Task ServeAsync(HttpContext http, params string[] more)
    {
        using var git = Start(["upload-pack", "--stateless-rpc", .. more, Repository]);
        var body =
            http.Request.Headers.ContentEncoding == "gzip"
                ? new GZipStream(http.Request.Body, CompressionMode.Decompress)
                : http.Request.Body;

        await body.CopyToAsync(git.StandardInput.BaseStream);
        git.StandardInput.Close();
        await git.StandardOutput.BaseStream.CopyToAsync(http.Response.Body);
        await git.WaitForExitAsync();
    }

    private static void Write(string repository, string path, string content)
    {
        var file = Path.Combine(repository, path);

        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
    }

    private string Git(params string[] arguments)
    {
        using var git = Start([
            "-c",
            "user.name=Tester",
            "-c",
            "user.email=tester@example.test",
            "-c",
            "commit.gpgsign=false",
            .. arguments,
        ]);
        var said = git.StandardOutput.ReadToEnd();

        git.WaitForExit();

        return git.ExitCode == 0
            ? said
            : throw new InvalidOperationException($"git {string.Join(' ', arguments)} failed");
    }

    private Process Start(IEnumerable<string> arguments) =>
        Process.Start(
            new ProcessStartInfo("git", arguments)
            {
                WorkingDirectory = Repository,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
            }
        )!;

    private static void MakeProgram(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            File.WriteAllText($"{path}.cmd", "@exit /b 0");

            return;
        }

        if (!File.Exists(path))
            File.WriteAllText(path, "#!/bin/sh\n");

        File.SetUnixFileMode(
            path,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
        );
    }
}

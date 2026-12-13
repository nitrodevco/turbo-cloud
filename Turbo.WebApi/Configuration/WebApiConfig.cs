using Turbo.Primitives.Settings;

namespace Turbo.WebApi.Configuration;

/// <summary>
/// The hotel's web host (<c>Turbo:WebApi</c>): the one address the public API, the admin API and
/// the gamedata files are served on. Each is turned on by its own section
/// (<c>Turbo:Web</c>, <c>Turbo:Admin</c>, <c>Turbo:Gamedata</c>); the host listens when any is.
/// </summary>
public sealed class WebApiConfig
{
    public const string SECTION_NAME = "Turbo:WebApi";

    /// <summary>
    /// Where the host listens. Loopback by default, for a reverse proxy in front, which decides
    /// which domain reaches which prefix: the public domain is not passed <c>/api/admin</c>.
    /// </summary>
    [StartupSetting]
    public string Url { get; init; } = "http://127.0.0.1:8090";
}

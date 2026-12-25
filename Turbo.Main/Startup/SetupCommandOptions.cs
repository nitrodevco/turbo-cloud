namespace Turbo.Main.Startup;

/// <summary>
/// What <c>Turbo.Main setup</c> was asked, and what is left over for the host's configuration. A
/// null <see cref="Data"/> or <see cref="Owner"/> is asked for; <see cref="NoOwner"/> makes none.
/// <see cref="Discord"/> is the owner's Discord account, asked for only of an owner asked for too.
/// </summary>
internal sealed record SetupCommandOptions(
    string? Data,
    string? Owner,
    string? Discord,
    bool NoOwner,
    bool Help,
    string? Error,
    string[] HostArgs
);

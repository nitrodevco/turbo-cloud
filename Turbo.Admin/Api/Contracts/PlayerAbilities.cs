namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// What the signed-in staff member may do to players from the panel: one flag per command node,
/// and whether they may create players, issue login tickets, manage accounts and mark system
/// accounts. Each action still runs through its command, or its own check, which also refuses
/// acting on someone who outranks them.
/// </summary>
public sealed record PlayerAbilities(
    bool Ban,
    bool Unban,
    bool Silence,
    bool Tradelock,
    bool SafetyLock,
    bool Disconnect,
    bool Warn,
    bool Alert,
    bool Give,
    bool GiveBadge,
    bool TakeBadge,
    bool GiveItem,
    bool Gift,
    bool CreatePlayers,
    bool IssueTickets,
    bool ManageAccounts,
    bool MarkSystemAccounts
);

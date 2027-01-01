namespace Turbo.Rooms.Configuration;

/// <summary>
/// Wired chests: how much they hold, what buying more costs, and the bounds of the windows that
/// list them. The capacities and costs ship as the client's own defaults (its config keys
/// <c>wired.furni_chest.*</c>, <c>wired.coins_chest.*</c>, <c>wired.chests.*</c>); a hotel that
/// changes one changes the other, or the client shows numbers the server does not keep.
/// </summary>
public class WiredChestConfig
{
    public const string SECTION_NAME = "Turbo:WiredChests";

    /// <summary>What a furni chest holds before any upgrade, in items.</summary>
    public int FurniInitialCapacity { get; init; } = 1000;

    /// <summary>Items each capacity upgrade adds to a furni chest.</summary>
    public int FurniUpgradeCapacity { get; init; } = 1000;

    public int FurniMaxUpgrades { get; init; } = 9;

    /// <summary>What a starter furni chest holds; a starter chest is never upgraded.</summary>
    public int FurniStarterCapacity { get; init; } = 100;

    /// <summary>What a credit chest holds before any upgrade, in credits.</summary>
    public int CoinsInitialCapacity { get; init; } = 5000;

    public int CoinsUpgradeCapacity { get; init; } = 5000;

    public int CoinsMaxUpgrades { get; init; } = 19;

    public int CoinsStarterCapacity { get; init; } = 500;

    /// <summary>The part of a chest's furni name that marks it a starter chest.</summary>
    public string StarterInfix { get; init; } = "_starter";

    /// <summary>Credits one capacity upgrade costs.</summary>
    public int UpgradeCostCredits { get; init; } = 10;

    /// <summary>Diamonds one capacity upgrade costs.</summary>
    public int UpgradeCostDiamonds { get; init; } = 10;

    /// <summary>The activity point type diamonds are kept under.</summary>
    public int DiamondsActivityPointType { get; init; } = 5;

    /// <summary>
    /// Whether chest settings whose name or description the word filter would change are refused
    /// with Habbo's <c>wiredfurni.error.unacceptable_chest_name</c> / <c>unacceptable_chest_desc</c>
    /// (when the hotel sends them is inferred from the texts). Off saves them filtered.
    /// </summary>
    public bool RefuseUnacceptableText { get; init; } = true;

    public int NameMaxLength { get; init; } = 30;
    public int DescriptionMaxLength { get; init; } = 200;

    /// <summary>The most items a chest can show above itself when open.</summary>
    public int MaxPreviewItems { get; init; } = 4;

    /// <summary>Items per contents packet when a furni chest is opened.</summary>
    public int ContentsFragmentSize { get; init; } = 500;

    /// <summary>Players one chest keeps up to date while they look inside; more are refused.</summary>
    public int MaxViewersPerChest { get; init; } = 50;

    /// <summary>Items one deposit may offer.</summary>
    public int MaxItemsPerDeposit { get; init; } = 500;

    /// <summary>The most transactions one page of the logs window lists.</summary>
    public int MaxLogPageSize { get; init; } = 50;

    /// <summary>
    /// Transactions one chest's log keeps; each new one past it drops the oldest. The hotel's
    /// <c>wired.chests_max_logs</c>, which the client does not read. Zero or less keeps them all.
    /// </summary>
    public int MaxLogsPerChest { get; init; } = 2000;

    /// <summary>Item types one log details window lists before it says there are more.</summary>
    public int MaxLogDetailItemTypes { get; init; } = 100;

    /// <summary>
    /// Whether a chest's owner gets the notifications they ticked in its notification settings
    /// (<c>wired_chests.*</c> bubbles, kept for them while offline). Off, the settings are only stored.
    /// </summary>
    public bool NotificationsEnabled { get; init; } = true;

    /// <summary>
    /// Notifications to chest owners a room keeps while the ones before them go out; past it the
    /// oldest goes first. Reached only when the database or the owners' sessions answer slowly.
    /// </summary>
    public int MaxPendingNotices { get; init; } = 100;

    /// <summary>
    /// The link a chest notification carries, <c>{0}</c> the chest's room id: clicking the bubble
    /// asks whether to go to the chest's room (<c>wiredchests.notification_settings.notification_info.desc</c>).
    /// Habbo sends <c>navigator/ask_forward/&lt;room id&gt;</c>, no <c>event:</c> (official client
    /// captures 2026-10-24, 14 of 14 chest_empty and chest_wired_transaction notices); a bubble
    /// opens any link as a client link (HabboNotifications.showNotification), and the navigator
    /// asks for the room's info, then whether to go there (HabboNewNavigator.linkReceived,
    /// onRoomInfo). Empty sends none.
    /// </summary>
    public string NotificationLink { get; init; } = "navigator/ask_forward/{0}";

    /// <summary>
    /// What a chest notification calls a furni chest nobody named, in the hotel's language. Habbo
    /// sends <c>chest_name</c> "your Furni Chest" for one (official client capture
    /// 2026-10-24T16-15-50: its <c>chest_name</c> data empty); it is no client text.
    /// </summary>
    public string UnnamedFurniChestName { get; init; } = "your Furni Chest";

    /// <summary>The same for a credit chest: "your Credit Chest" (official client captures 2026-10-24).</summary>
    public string UnnamedCreditChestName { get; init; } = "your Credit Chest";

    // A contract, as its editor bounds it.

    /// <summary>Payment options a contract may offer.</summary>
    public int MaxContractRules { get; init; } = 3;

    /// <summary>Elements in one option, or in what a contract gives.</summary>
    public int MaxContractNodes { get; init; } = 5;

    public int MaxContractCoins { get; init; } = 100000;
    public int MaxContractFurni { get; init; } = 500;
    public int ContractReceiveTextMaxLength { get; init; } = 60;
    public int ContractRewardTextMaxLength { get; init; } = 200;

    /// <summary>The most times one transaction may repeat its contract.</summary>
    public int MaxTransactionMultiplier { get; init; } = 500;

    /// <summary>
    /// How long a trade wired cancelled stays open in case the same stack opens a new one, which
    /// then replaces it without the window closing. Habbo closed the window as the stack ran, so
    /// this is only as long as the stack needs to open the new one.
    /// </summary>
    public int CancelGraceMs { get; init; } = 100;

    /// <summary>
    /// How long an open trade with wired keeps the player's trade grain loaded past its last
    /// action (at least to a contract's timeout). It is memory only, so a grain collected for
    /// idleness while the window is open would forget it.
    /// </summary>
    public int TradeKeepAliveMinutes { get; init; } = 30;

    /// <summary>
    /// Whether a final confirm sent before accepting ends the trade as invalid (nothing moves),
    /// as official does; otherwise it is ignored and the trade stays open.
    /// </summary>
    public bool CancelUnacceptedConfirm { get; init; } = true;
}

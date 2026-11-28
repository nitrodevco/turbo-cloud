namespace Turbo.Inventory.Configuration;

public class InventoryConfig
{
    public const string SECTION_NAME = "Turbo:Inventory";

    /// <summary>Pets a player may own, placed or not.</summary>
    public int MaxPets { get; init; } = 300;

    /// <summary>Bots a player may own; the client drops arrivals past its own cap of 150.</summary>
    public int MaxBots { get; init; } = 150;

    /// <summary>Badges a player can wear at once; the client has five slots.</summary>
    public int MaxActiveBadges { get; init; } = 5;

    /// <summary>Items per fragment of the furni tab.</summary>
    public int FurnitureInventoryFragmentSize { get; init; } = 100;

    /// <summary>Seconds between retries of committed trades' inventory reconciliation.</summary>
    public int TradeRecoveryIntervalSeconds { get; init; } = 5;

    /// <summary>Pending trade receipts considered in one recovery pass.</summary>
    public int TradeRecoveryBatchSize { get; init; } = 100;

    /// <summary>Pets per fragment of the pets tab.</summary>
    public int PetInventoryFragmentSize { get; init; } = 100;

    /// <summary>
    /// Rooms the By Room tab lists at most (client build 116): those holding the most of the
    /// player's furniture. The client receives the list in one packet.
    /// </summary>
    public int FurniByRoomMaxRooms { get; init; } = 500;

    /// <summary>Badges per fragment of the badges tab.</summary>
    public int BadgeInventoryFragmentSize { get; init; } = 500;

    /// <summary>
    /// How many "new" items a player keeps per inventory tab. A player who never opens a tab
    /// would otherwise grow the list forever; past this, the oldest stop being new.
    /// </summary>
    public int MaxUnseenItemsPerCategory { get; init; } = 500;

    /// <summary>
    /// Sheets in a post-it pad bought from the catalogue, when its product does not sell a pad of
    /// more than one; Habbo's pads hold 20. Each sheet stuck to a wall is one note.
    /// </summary>
    public int PostItPadSheets { get; init; } = 20;

    public int PetStartEnergy { get; init; } = 100;
    public int PetStartNutrition { get; init; } = 100;
    public int PetNameMinLength { get; init; } = 1;
    public int PetNameMaxLength { get; init; } = 15;

    /// <summary>
    /// Credits a player is charged for sending a pet to retirement, which deletes it for good;
    /// 0 makes it free. A player who cannot pay keeps the pet. The client shows the number in its
    /// confirmation as "n credits" and does not say which way they go: here they are a charge,
    /// never a payout.
    /// </summary>
    public int PetRetirementCreditsPrice { get; init; } = 0;

    /// <summary>Name given to a bot bought from the catalog when its product has none.</summary>
    public string BotDefaultName { get; init; } = "Bot";
    public string BotDefaultMotto { get; init; } = string.Empty;
    public int BotDefaultChatDelaySeconds { get; init; } = 7;
}

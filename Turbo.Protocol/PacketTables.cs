using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using Turbo.Primitives.Messages.Outgoing.Advertisement;
using Turbo.Primitives.Messages.Outgoing.Availability;
using Turbo.Primitives.Messages.Outgoing.Avatar;
using Turbo.Primitives.Messages.Outgoing.Callforhelp;
using Turbo.Primitives.Messages.Outgoing.Camera;
using Turbo.Primitives.Messages.Outgoing.Campaign;
using Turbo.Primitives.Messages.Outgoing.Catalog;
using Turbo.Primitives.Messages.Outgoing.Collectibles;
using Turbo.Primitives.Messages.Outgoing.Competition;
using Turbo.Primitives.Messages.Outgoing.Crafting;
using Turbo.Primitives.Messages.Outgoing.Error;
using Turbo.Primitives.Messages.Outgoing.Friendfurni;
using Turbo.Primitives.Messages.Outgoing.FriendList;
using Turbo.Primitives.Messages.Outgoing.Game.Directory;
using Turbo.Primitives.Messages.Outgoing.Game.Lobby;
using Turbo.Primitives.Messages.Outgoing.Game.Score;
using Turbo.Primitives.Messages.Outgoing.Game.Snowwar.Arena;
using Turbo.Primitives.Messages.Outgoing.Game.Snowwar.Ingame;
using Turbo.Primitives.Messages.Outgoing.Gifts;
using Turbo.Primitives.Messages.Outgoing.Groupforums;
using Turbo.Primitives.Messages.Outgoing.Habbicons;
using Turbo.Primitives.Messages.Outgoing.Handshake;
using Turbo.Primitives.Messages.Outgoing.Help;
using Turbo.Primitives.Messages.Outgoing.Hotlooks;
using Turbo.Primitives.Messages.Outgoing.Inventory.Achievements;
using Turbo.Primitives.Messages.Outgoing.Inventory.Avatareffect;
using Turbo.Primitives.Messages.Outgoing.Inventory.Badges;
using Turbo.Primitives.Messages.Outgoing.Inventory.Bots;
using Turbo.Primitives.Messages.Outgoing.Inventory.Clothing;
using Turbo.Primitives.Messages.Outgoing.Inventory.Furni;
using Turbo.Primitives.Messages.Outgoing.Inventory.Pets;
using Turbo.Primitives.Messages.Outgoing.Inventory.Purse;
using Turbo.Primitives.Messages.Outgoing.Inventory.Trading;
using Turbo.Primitives.Messages.Outgoing.Landingview;
using Turbo.Primitives.Messages.Outgoing.Landingview.Votes;
using Turbo.Primitives.Messages.Outgoing.Marketplace;
using Turbo.Primitives.Messages.Outgoing.Moderation;
using Turbo.Primitives.Messages.Outgoing.Mysterybox;
using Turbo.Primitives.Messages.Outgoing.Navigator;
using Turbo.Primitives.Messages.Outgoing.NewNavigator;
using Turbo.Primitives.Messages.Outgoing.Nft;
using Turbo.Primitives.Messages.Outgoing.Notifications;
using Turbo.Primitives.Messages.Outgoing.Nux;
using Turbo.Primitives.Messages.Outgoing.Perk;
using Turbo.Primitives.Messages.Outgoing.Poll;
using Turbo.Primitives.Messages.Outgoing.Preferences;
using Turbo.Primitives.Messages.Outgoing.Quest;
using Turbo.Primitives.Messages.Outgoing.Recycler;
using Turbo.Primitives.Messages.Outgoing.Room.Action;
using Turbo.Primitives.Messages.Outgoing.Room.Bots;
using Turbo.Primitives.Messages.Outgoing.Room.Chat;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Messages.Outgoing.Room.Furniture;
using Turbo.Primitives.Messages.Outgoing.Room.Layout;
using Turbo.Primitives.Messages.Outgoing.Room.Permissions;
using Turbo.Primitives.Messages.Outgoing.Room.Pets;
using Turbo.Primitives.Messages.Outgoing.Room.Session;
using Turbo.Primitives.Messages.Outgoing.Roomsettings;
using Turbo.Primitives.Messages.Outgoing.Sound;
using Turbo.Primitives.Messages.Outgoing.Talent;
using Turbo.Primitives.Messages.Outgoing.Tracking;
using Turbo.Primitives.Messages.Outgoing.Turbo;
using Turbo.Primitives.Messages.Outgoing.Userclassification;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents.Wiredmenu;
using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Messages.Outgoing.Vault;
using Turbo.Primitives.Networking.Features;
using Turbo.Primitives.Networking.Protocol;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Parsers.Advertisement;
using Turbo.Protocol.Parsers.Avatar;
using Turbo.Protocol.Parsers.Camera;
using Turbo.Protocol.Parsers.Campaign;
using Turbo.Protocol.Parsers.Catalog;
using Turbo.Protocol.Parsers.Collectibles;
using Turbo.Protocol.Parsers.Competition;
using Turbo.Protocol.Parsers.Crafting;
using Turbo.Protocol.Parsers.Friendfurni;
using Turbo.Protocol.Parsers.FriendList;
using Turbo.Protocol.Parsers.Game.Arena;
using Turbo.Protocol.Parsers.Game.Directory;
using Turbo.Protocol.Parsers.Game.Ingame;
using Turbo.Protocol.Parsers.Game.Lobby;
using Turbo.Protocol.Parsers.Game.Score;
using Turbo.Protocol.Parsers.Gifts;
using Turbo.Protocol.Parsers.Groupforums;
using Turbo.Protocol.Parsers.Habbicons;
using Turbo.Protocol.Parsers.Handshake;
using Turbo.Protocol.Parsers.Help;
using Turbo.Protocol.Parsers.Hotlooks;
using Turbo.Protocol.Parsers.Inventory.Achievements;
using Turbo.Protocol.Parsers.Inventory.Avatareffect;
using Turbo.Protocol.Parsers.Inventory.Badges;
using Turbo.Protocol.Parsers.Inventory.Bots;
using Turbo.Protocol.Parsers.Inventory.Furni;
using Turbo.Protocol.Parsers.Inventory.Pets;
using Turbo.Protocol.Parsers.Inventory.Purse;
using Turbo.Protocol.Parsers.Inventory.Trading;
using Turbo.Protocol.Parsers.Landingview;
using Turbo.Protocol.Parsers.Landingview.Votes;
using Turbo.Protocol.Parsers.Marketplace;
using Turbo.Protocol.Parsers.Moderator;
using Turbo.Protocol.Parsers.Mysterybox;
using Turbo.Protocol.Parsers.Navigator;
using Turbo.Protocol.Parsers.NewNavigator;
using Turbo.Protocol.Parsers.Nft;
using Turbo.Protocol.Parsers.Notifications;
using Turbo.Protocol.Parsers.Nux;
using Turbo.Protocol.Parsers.Poll;
using Turbo.Protocol.Parsers.Preferences;
using Turbo.Protocol.Parsers.Quest;
using Turbo.Protocol.Parsers.Recycler;
using Turbo.Protocol.Parsers.Register;
using Turbo.Protocol.Parsers.Room.Action;
using Turbo.Protocol.Parsers.Room.Avatar;
using Turbo.Protocol.Parsers.Room.Bots;
using Turbo.Protocol.Parsers.Room.Chat;
using Turbo.Protocol.Parsers.Room.Engine;
using Turbo.Protocol.Parsers.Room.Furniture;
using Turbo.Protocol.Parsers.Room.Layout;
using Turbo.Protocol.Parsers.Room.Pets;
using Turbo.Protocol.Parsers.Room.Session;
using Turbo.Protocol.Parsers.Roomdirectory;
using Turbo.Protocol.Parsers.RoomSettings;
using Turbo.Protocol.Parsers.Sound;
using Turbo.Protocol.Parsers.Talent;
using Turbo.Protocol.Parsers.Tracking;
using Turbo.Protocol.Parsers.Turbo;
using Turbo.Protocol.Parsers.Userclassification;
using Turbo.Protocol.Parsers.Userdefinedroomevents;
using Turbo.Protocol.Parsers.Userdefinedroomevents.Wiredlink;
using Turbo.Protocol.Parsers.Userdefinedroomevents.Wiredmenu;
using Turbo.Protocol.Parsers.Users;
using Turbo.Protocol.Parsers.Vault;
using Turbo.Protocol.Serializers.Advertisement;
using Turbo.Protocol.Serializers.Availability;
using Turbo.Protocol.Serializers.Avatar;
using Turbo.Protocol.Serializers.Callforhelp;
using Turbo.Protocol.Serializers.Camera;
using Turbo.Protocol.Serializers.Campaign;
using Turbo.Protocol.Serializers.Catalog;
using Turbo.Protocol.Serializers.Collectibles;
using Turbo.Protocol.Serializers.Competition;
using Turbo.Protocol.Serializers.Crafting;
using Turbo.Protocol.Serializers.Error;
using Turbo.Protocol.Serializers.Friendfurni;
using Turbo.Protocol.Serializers.FriendList;
using Turbo.Protocol.Serializers.Game.Directory;
using Turbo.Protocol.Serializers.Game.Lobby;
using Turbo.Protocol.Serializers.Game.Score;
using Turbo.Protocol.Serializers.Game.Snowwar.Arena;
using Turbo.Protocol.Serializers.Game.Snowwar.Ingame;
using Turbo.Protocol.Serializers.Gifts;
using Turbo.Protocol.Serializers.Groupforums;
using Turbo.Protocol.Serializers.Habbicons;
using Turbo.Protocol.Serializers.Handshake;
using Turbo.Protocol.Serializers.Help;
using Turbo.Protocol.Serializers.Hotlooks;
using Turbo.Protocol.Serializers.Inventory.Achievements;
using Turbo.Protocol.Serializers.Inventory.Avatareffect;
using Turbo.Protocol.Serializers.Inventory.Badges;
using Turbo.Protocol.Serializers.Inventory.Bots;
using Turbo.Protocol.Serializers.Inventory.Clothing;
using Turbo.Protocol.Serializers.Inventory.Furni;
using Turbo.Protocol.Serializers.Inventory.Pets;
using Turbo.Protocol.Serializers.Inventory.Purse;
using Turbo.Protocol.Serializers.Inventory.Trading;
using Turbo.Protocol.Serializers.Landingview;
using Turbo.Protocol.Serializers.Landingview.Votes;
using Turbo.Protocol.Serializers.Marketplace;
using Turbo.Protocol.Serializers.Moderation;
using Turbo.Protocol.Serializers.Mysterybox;
using Turbo.Protocol.Serializers.Navigator;
using Turbo.Protocol.Serializers.NewNavigator;
using Turbo.Protocol.Serializers.Nft;
using Turbo.Protocol.Serializers.Notifications;
using Turbo.Protocol.Serializers.Nux;
using Turbo.Protocol.Serializers.Perk;
using Turbo.Protocol.Serializers.Poll;
using Turbo.Protocol.Serializers.Preferences;
using Turbo.Protocol.Serializers.Quest;
using Turbo.Protocol.Serializers.Recycler;
using Turbo.Protocol.Serializers.Room.Action;
using Turbo.Protocol.Serializers.Room.Bots;
using Turbo.Protocol.Serializers.Room.Chat;
using Turbo.Protocol.Serializers.Room.Engine;
using Turbo.Protocol.Serializers.Room.Furniture;
using Turbo.Protocol.Serializers.Room.Layout;
using Turbo.Protocol.Serializers.Room.Permissions;
using Turbo.Protocol.Serializers.Room.Pets;
using Turbo.Protocol.Serializers.Room.Session;
using Turbo.Protocol.Serializers.Roomsettings;
using Turbo.Protocol.Serializers.Sound;
using Turbo.Protocol.Serializers.Talent;
using Turbo.Protocol.Serializers.Tracking;
using Turbo.Protocol.Serializers.Turbo;
using Turbo.Protocol.Serializers.Userclassification;
using Turbo.Protocol.Serializers.Userdefinedroomevents;
using Turbo.Protocol.Serializers.Userdefinedroomevents.Wiredmenu;
using Turbo.Protocol.Serializers.Users;
using Turbo.Protocol.Serializers.Vault;

namespace Turbo.Protocol;

/// <summary>
/// Every packet the server reads and writes, registered by name (<see cref="MessageEvent"/>,
/// <see cref="MessageComposer"/>) and keyed by the header <paramref name="ids"/> gives that name.
/// Built whole for one id map and never changed; <see cref="PacketProtocol"/> swaps in another.
/// </summary>
internal sealed class PacketTables(PacketIdMap ids)
{
    public PacketIdMap Ids { get; } = ids;

    #region Incoming
    // Frozen: built once at startup and read for every packet in and out.
    public IDictionary<int, IParser> Parsers { get; } =
        new Dictionary<int, IParser>
        {
            #region Advertisement
            {
                ids.Incoming(MessageEvent.GetInterstitialMessageEvent),
                new GetInterstitialMessageParser()
            },
            {
                ids.Incoming(MessageEvent.InterstitialShownMessageEvent),
                new InterstitialShownMessageParser()
            },
            #endregion

            #region Avatar
            {
                ids.Incoming(MessageEvent.ChangeUserNameInRoomMessageEvent),
                new ChangeUserNameInRoomMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ChangeUserNameMessageEvent),
                new ChangeUserNameMessageParser()
            },
            {
                ids.Incoming(MessageEvent.CheckUserNameMessageEvent),
                new CheckUserNameMessageParser()
            },
            { ids.Incoming(MessageEvent.GetWardrobeMessageEvent), new GetWardrobeMessageParser() },
            {
                ids.Incoming(MessageEvent.SaveWardrobeOutfitMessageEvent),
                new SaveWardrobeOutfitMessageParser()
            },
            // Build 116's paid name change; the headers are the port's own.
            {
                ids.Incoming(MessageEvent.PurchaseNameChangeMessageEvent),
                new PurchaseNameChangeMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ReleaseReservedNameMessageEvent),
                new ReleaseReservedNameMessageParser()
            },
            // Build 153's avatar switcher; the headers are the port's own.
            {
                ids.Incoming(MessageEvent.GetAvatarListMessageEvent),
                new GetAvatarListMessageParser()
            },
            {
                ids.Incoming(MessageEvent.CreateAvatarMessageEvent),
                new CreateAvatarMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SwitchAvatarMessageEvent),
                new SwitchAvatarMessageParser()
            },
            #endregion

            #region Camera
            {
                ids.Incoming(MessageEvent.PhotoCompetitionMessageEvent),
                new PhotoCompetitionMessageParser()
            },
            {
                ids.Incoming(MessageEvent.PublishPhotoMessageEvent),
                new PublishPhotoMessageParser()
            },
            {
                ids.Incoming(MessageEvent.PurchasePhotoMessageEvent),
                new PurchasePhotoMessageParser()
            },
            { ids.Incoming(MessageEvent.RenderRoomMessageEvent), new RenderRoomMessageParser() },
            {
                ids.Incoming(MessageEvent.RenderRoomThumbnailMessageEvent),
                new RenderRoomThumbnailMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RequestCameraConfigurationMessageEvent),
                new RequestCameraConfigurationMessageParser()
            },
            #endregion

            #region Campaign
            {
                ids.Incoming(MessageEvent.OpenCampaignCalendarDoorAsStaffMessageEvent),
                new OpenCampaignCalendarDoorAsStaffMessageParser()
            },
            {
                ids.Incoming(MessageEvent.OpenCampaignCalendarDoorMessageEvent),
                new OpenCampaignCalendarDoorMessageParser()
            },
            #endregion

            #region Catalog
            {
                ids.Incoming(MessageEvent.BuildersClubPlaceRoomItemMessageEvent),
                new BuildersClubPlaceRoomItemMessageParser()
            },
            {
                ids.Incoming(MessageEvent.BuildersClubPlaceWallItemMessageEvent),
                new BuildersClubPlaceWallItemMessageParser()
            },
            {
                ids.Incoming(MessageEvent.BuildersClubQueryFurniCountMessageEvent),
                new BuildersClubQueryFurniCountMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetBonusRareInfoMessageEvent),
                new GetBonusRareInfoMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetBundleDiscountRulesetMessageEvent),
                new GetBundleDiscountRulesetMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetCatalogIndexMessageEvent),
                new GetCatalogIndexMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetCatalogPageMessageEvent),
                new GetCatalogPageMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetCatalogPageWithEarliestExpiryMessageEvent),
                new GetCatalogPageWithEarliestExpiryMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetClubGiftMessageEvent),
                new GetClubGiftInfoMessageParser()
            },
            {
                ids.Incoming(MessageEvent.HasClaimedProductMessageEvent),
                new HasClaimedProductMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ClaimProductMessageEvent),
                new ClaimProductMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetClubOffersMessageEvent),
                new GetClubOffersMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetGiftWrappingConfigurationMessageEvent),
                new GetGiftWrappingConfigurationMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetHabboClubExtendOfferMessageEvent),
                new GetHabboClubExtendOfferMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetIsOfferGiftableMessageEvent),
                new GetIsOfferGiftableMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetLimitedOfferAppearingNextMessageEvent),
                new GetLimitedOfferAppearingNextMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetNextTargetedOfferMessageEvent),
                new GetNextTargetedOfferMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetProductOfferMessageEvent),
                new GetProductOfferMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetRoomAdPurchaseInfoMessageEvent),
                new GetRoomAdPurchaseInfoMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetSeasonalCalendarDailyMessageEvent),
                new GetSeasonalCalendarDailyOfferMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetSellablePetPalettesMessageEvent),
                new GetSellablePetPalettesMessageParser()
            },
            {
                ids.Incoming(MessageEvent.MarkCatalogNewAdditionsPageOpenedMessageEvent),
                new MarkCatalogNewAdditionsPageOpenedMessageParser()
            },
            {
                ids.Incoming(MessageEvent.PurchaseBasicMembershipExtensionMessageEvent),
                new PurchaseBasicMembershipExtensionMessageParser()
            },
            {
                ids.Incoming(MessageEvent.PurchaseFromCatalogAsGiftMessageEvent),
                new PurchaseFromCatalogAsGiftMessageParser()
            },
            {
                ids.Incoming(MessageEvent.PurchaseFromCatalogMessageEvent),
                new PurchaseFromCatalogMessageParser()
            },
            {
                ids.Incoming(MessageEvent.PurchaseRoomAdMessageEvent),
                new PurchaseRoomAdMessageParser()
            },
            {
                ids.Incoming(MessageEvent.PurchaseTargetedOfferMessageEvent),
                new PurchaseTargetedOfferMessageParser()
            },
            {
                ids.Incoming(MessageEvent.PurchaseVipMembershipExtensionMessageEvent),
                new PurchaseVipMembershipExtensionMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RedeemVoucherMessageEvent),
                new RedeemVoucherMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RoomAdPurchaseInitiatedMessageEvent),
                new RoomAdPurchaseInitiatedMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SelectClubGiftMessageEvent),
                new SelectClubGiftMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetTargetedOfferStateMessageEvent),
                new SetTargetedOfferStateMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ShopTargetedOfferViewedMessageEvent),
                new ShopTargetedOfferViewedMessageParser()
            },
            #endregion

            #region Collectibles
            {
                ids.Incoming(MessageEvent.GetCollectibleMintableItemTypesMessageEvent),
                new GetCollectibleMintableItemTypesMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetCollectibleMintingEnabledMessageEvent),
                new GetCollectibleMintingEnabledMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetCollectibleMintTokensMessageEvent),
                new GetCollectibleMintTokensMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetCollectibleWalletAddressesMessageEvent),
                new GetCollectibleWalletAddressesMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetCollectorScoreMessageEvent),
                new GetCollectorScoreMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetMintTokenOffersMessageEvent),
                new GetMintTokenOffersMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetNftClaimsMessageEvent),
                new GetNftClaimsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetNftCollectionsMessageEvent),
                new GetNftCollectionsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetNftStoreOffersMessageEvent),
                new GetNftStoreOffersMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetNftTransferFeeMessageEvent),
                new GetNftTransferFeeMessageParser()
            },
            { ids.Incoming(MessageEvent.MintItemMessageEvent), new MintItemMessageParser() },
            {
                ids.Incoming(MessageEvent.NftCollectiblesClaimBonusItemMessageEvent),
                new NftCollectiblesClaimBonusItemMessageParser()
            },
            {
                ids.Incoming(MessageEvent.NftCollectiblesClaimRewardItemMessageEvent),
                new NftCollectiblesClaimRewardItemMessageParser()
            },
            {
                ids.Incoming(MessageEvent.NftTransferAssetsMessageEvent),
                new NftTransferAssetsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.PurchaseMintTokenMessageEvent),
                new PurchaseMintTokenMessageParser()
            },
            #endregion

            #region Competition
            {
                ids.Incoming(MessageEvent.ForwardToACompetitionRoomMessageEvent),
                new ForwardToACompetitionRoomMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ForwardToASubmittableRoomMessageEvent),
                new ForwardToASubmittableRoomMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ForwardToRandomCompetitionRoomMessageEvent),
                new ForwardToRandomCompetitionRoomMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetCurrentTimingCodeMessageEvent),
                new GetCurrentTimingCodeMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetIsUserPartOfCompetitionMessageEvent),
                new GetIsUserPartOfCompetitionMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetSecondsUntilMessageEvent),
                new GetSecondsUntilMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RoomCompetitionInitMessageEvent),
                new RoomCompetitionInitMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SubmitRoomToCompetitionMessageEvent),
                new SubmitRoomToCompetitionMessageParser()
            },
            { ids.Incoming(MessageEvent.VoteForRoomMessageEvent), new VoteForRoomMessageParser() },
            #endregion

            #region Crafting
            { ids.Incoming(MessageEvent.CraftMessageEvent), new CraftMessageParser() },
            { ids.Incoming(MessageEvent.CraftSecretMessageEvent), new CraftSecretMessageParser() },
            {
                ids.Incoming(MessageEvent.GetCraftableProductsMessageEvent),
                new GetCraftableProductsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetCraftingRecipeMessageEvent),
                new GetCraftingRecipeMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetCraftingRecipesAvailableMessageEvent),
                new GetCraftingRecipesAvailableMessageParser()
            },
            #endregion

            #region Friendfurni
            {
                ids.Incoming(MessageEvent.FriendFurniConfirmLockMessageEvent),
                new FriendFurniConfirmLockMessageParser()
            },
            #endregion

            #region FriendList
            {
                ids.Incoming(MessageEvent.AcceptFriendMessageEvent),
                new AcceptFriendMessageParser()
            },
            {
                ids.Incoming(MessageEvent.DeclineFriendMessageEvent),
                new DeclineFriendMessageParser()
            },
            {
                ids.Incoming(MessageEvent.FindNewFriendsMessageEvent),
                new FindNewFriendsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.FollowFriendMessageEvent),
                new FollowFriendMessageParser()
            },
            {
                ids.Incoming(MessageEvent.FriendListUpdateMessageEvent),
                new FriendListUpdateMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetFriendRequestsMessageEvent),
                new GetFriendRequestsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetMessengerHistoryMessageEvent),
                new GetMessengerHistoryMessageParser()
            },
            { ids.Incoming(MessageEvent.HabboSearchMessageEvent), new HabboSearchMessageParser() },
            {
                ids.Incoming(MessageEvent.MessengerInitMessageEvent),
                new MessengerInitMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RemoveFriendMessageEvent),
                new RemoveFriendMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RequestFriendMessageEvent),
                new RequestFriendMessageParser()
            },
            { ids.Incoming(MessageEvent.SendMsgMessageEvent), new SendMsgMessageParser() },
            {
                ids.Incoming(MessageEvent.SendHabbiconMessageEvent),
                new SendHabbiconMessageParser()
            },
            { ids.Incoming(MessageEvent.BuyHabbiconMessageEvent), new BuyHabbiconMessageParser() },
            {
                ids.Incoming(MessageEvent.BuyHabbiconCollectionMessageEvent),
                new BuyHabbiconCollectionMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ClaimHabbiconMessageEvent),
                new ClaimHabbiconMessageParser()
            },
            {
                ids.Incoming(MessageEvent.FavoriteHabbiconMessageEvent),
                new FavoriteHabbiconMessageParser()
            },
            {
                ids.Incoming(MessageEvent.UnfavoriteHabbiconMessageEvent),
                new UnfavoriteHabbiconMessageParser()
            },
            {
                ids.Incoming(MessageEvent.TriggerHabbiconMessageEvent),
                new TriggerHabbiconMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetHabbiconInfoMessageEvent),
                new GetHabbiconInfoMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetHabbiconShopDataMessageEvent),
                new GetHabbiconShopDataMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SendRoomInviteMessageEvent),
                new SendRoomInviteMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetRelationshipStatusMessageEvent),
                new SetRelationshipStatusMessageParser()
            },
            { ids.Incoming(MessageEvent.VisitUserMessageEvent), new VisitUserMessageParser() },
            #endregion

            #region Game

            #region Game Arena
            {
                ids.Incoming(MessageEvent.Game2ExitGameMessageEvent),
                new Game2ExitGameMessageParser()
            },
            {
                ids.Incoming(MessageEvent.Game2GameChatMessageEvent),
                new Game2GameChatMessageParser()
            },
            {
                ids.Incoming(MessageEvent.Game2LoadStageReadyMessageEvent),
                new Game2LoadStageReadyMessageParser()
            },
            {
                ids.Incoming(MessageEvent.Game2PlayAgainMessageEvent),
                new Game2PlayAgainMessageParser()
            },
            #endregion

            #region Game Directory
            {
                ids.Incoming(MessageEvent.Game2CheckGameDirectoryStatusMessageEvent),
                new Game2CheckGameDirectoryStatusMessageParser()
            },
            {
                ids.Incoming(MessageEvent.Game2GetAccountGameStatusMessageEvent),
                new Game2GetAccountGameStatusMessageParser()
            },
            {
                ids.Incoming(MessageEvent.Game2LeaveGameMessageEvent),
                new Game2LeaveGameMessageParser()
            },
            {
                ids.Incoming(MessageEvent.Game2QuickJoinGameMessageEvent),
                new Game2QuickJoinGameMessageParser()
            },
            {
                ids.Incoming(MessageEvent.Game2StartSnowWarMessageEvent),
                new Game2StartSnowWarMessageParser()
            },
            #endregion

            #region Game Ingame
            {
                ids.Incoming(MessageEvent.Game2MakeSnowballMessageEvent),
                new Game2MakeSnowballMessageParser()
            },
            {
                ids.Incoming(MessageEvent.Game2RequestFullStatusUpdateMessageEvent),
                new Game2RequestFullStatusUpdateMessageParser()
            },
            {
                ids.Incoming(MessageEvent.Game2SetUserMoveTargetMessageEvent),
                new Game2SetUserMoveTargetMessageParser()
            },
            {
                ids.Incoming(MessageEvent.Game2ThrowSnowballAtHumanMessageEvent),
                new Game2ThrowSnowballAtHumanMessageParser()
            },
            {
                ids.Incoming(MessageEvent.Game2ThrowSnowballAtPositionMessageEvent),
                new Game2ThrowSnowballAtPositionMessageParser()
            },
            #endregion

            #region Game Lobby
            {
                ids.Incoming(MessageEvent.GetResolutionAchievementsMessageEvent),
                new GetResolutionAchievementsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ResetResolutionAchievementMessageEvent),
                new ResetResolutionAchievementMessageParser()
            },
            /* {
                ids.Incoming(MessageEvent.GetUserGameAchievementsMessageEvent),
                new GetUserGameAchievementsMessageParser()
            }, */
            #endregion

            #region Game Score
            {
                ids.Incoming(MessageEvent.Game2GetFriendsLeaderboardMessageEvent),
                new Game2GetFriendsLeaderboardMessageParser()
            },
            {
                ids.Incoming(MessageEvent.Game2GetTotalGroupLeaderboardMessageEvent),
                new Game2GetTotalGroupLeaderboardMessageParser()
            },
            {
                ids.Incoming(MessageEvent.Game2GetTotalLeaderboardMessageEvent),
                new Game2GetTotalLeaderboardMessageParser()
            },
            {
                ids.Incoming(MessageEvent.Game2GetWeeklyFriendsLeaderboardMessageEvent),
                new Game2GetWeeklyFriendsLeaderboardMessageParser()
            },
            {
                ids.Incoming(MessageEvent.Game2GetWeeklyGroupLeaderboardMessageEvent),
                new Game2GetWeeklyGroupLeaderboardMessageParser()
            },
            {
                ids.Incoming(MessageEvent.Game2GetWeeklyLeaderboardMessageEvent),
                new Game2GetWeeklyLeaderboardMessageParser()
            },
            /* {
                ids.Incoming(MessageEvent.GetFriendsWeeklyCompetitiveLeaderboardMessageEvent),
                new GetFriendsWeeklyCompetitiveLeaderboardMessageParser()
            }, */

            /* {
                ids.Incoming(MessageEvent.GetWeeklyCompetitiveLeaderboardMessageEvent),
                new GetWeeklyCompetitiveLeaderboardMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetWeeklyGameRewardMessageEvent),
                new GetWeeklyGameRewardMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetWeeklyGameRewardWinnersMessageEvent),
                new GetWeeklyGameRewardWinnersMessageParser()
            }, */
            #endregion

            #endregion

            #region Gifts
            {
                ids.Incoming(MessageEvent.ResetPhoneNumberStateMessageEvent),
                new ResetPhoneNumberStateMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetPhoneNumberVerificationStatusMessageEvent),
                new SetPhoneNumberVerificationStatusMessageParser()
            },
            {
                ids.Incoming(MessageEvent.TryPhoneNumberMessageEvent),
                new TryPhoneNumberMessageParser()
            },
            { ids.Incoming(MessageEvent.VerifyCodeMessageEvent), new VerifyCodeMessageParser() },
            #endregion

            #region GroupForums
            {
                ids.Incoming(MessageEvent.GetForumsListMessageEvent),
                new GetForumsListMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetForumStatsMessageEvent),
                new GetForumStatsMessageParser()
            },
            { ids.Incoming(MessageEvent.GetMessagesMessageEvent), new GetMessagesMessageParser() },
            { ids.Incoming(MessageEvent.GetThreadMessageEvent), new GetThreadMessageParser() },
            { ids.Incoming(MessageEvent.GetThreadsMessageEvent), new GetThreadsMessageParser() },
            {
                ids.Incoming(MessageEvent.GetUnreadForumsCountMessageEvent),
                new GetUnreadForumsCountMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ModerateMessageMessageEvent),
                new ModerateMessageMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ModerateThreadMessageEvent),
                new ModerateThreadMessageParser()
            },
            { ids.Incoming(MessageEvent.PostMessageMessageEvent), new PostMessageMessageParser() },
            {
                ids.Incoming(MessageEvent.UpdateForumReadMarkerMessageEvent),
                new UpdateForumReadMarkerMessageParser()
            },
            {
                ids.Incoming(MessageEvent.UpdateForumSettingsMessageEvent),
                new UpdateForumSettingsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.UpdateThreadMessageEvent),
                new UpdateThreadMessageParser()
            },
            #endregion

            #region Handshake
            { ids.Incoming(MessageEvent.ClientHelloMessageEvent), new ClientHelloMessageParser() },
            {
                ids.Incoming(MessageEvent.CompleteDiffieHandshakeMessageEvent),
                new CompleteDiffieHandshakeMessageParser()
            },
            { ids.Incoming(MessageEvent.DisconnectMessageEvent), new DisconnectMessageParser() },
            {
                ids.Incoming(MessageEvent.InfoRetrieveMessageEvent),
                new InfoRetrieveMessageParser()
            },
            {
                ids.Incoming(MessageEvent.InitDiffieHandshakeMessageEvent),
                new InitDiffieHandshakeMessageParser()
            },
            { ids.Incoming(MessageEvent.PongMessageEvent), new PongMessageParser() },
            { ids.Incoming(MessageEvent.SSOTicketMessageEvent), new SSOTicketMessageParser() },
            { ids.Incoming(MessageEvent.UniqueIDMessageEvent), new UniqueIdMessageParser() },
            {
                ids.Incoming(MessageEvent.VersionCheckMessageEvent),
                new VersionCheckMessageParser()
            },
            #endregion

            #region Help
            {
                ids.Incoming(MessageEvent.CallForHelpFromForumMessageMessageEvent),
                new CallForHelpFromForumMessageMessageParser()
            },
            {
                ids.Incoming(MessageEvent.CallForHelpFromForumThreadMessageEvent),
                new CallForHelpFromForumThreadMessageParser()
            },
            {
                ids.Incoming(MessageEvent.CallForHelpFromIMMessageEvent),
                new CallForHelpFromIMMessageParser()
            },
            {
                ids.Incoming(MessageEvent.CallForHelpFromPhotoMessageEvent),
                new CallForHelpFromPhotoMessageParser()
            },
            {
                ids.Incoming(MessageEvent.CallForHelpFromSelfieMessageEvent),
                new CallForHelpFromSelfieMessageParser()
            },
            { ids.Incoming(MessageEvent.CallForHelpMessageEvent), new CallForHelpMessageParser() },
            { ids.Incoming(MessageEvent.AppealCfhMessageEvent), new AppealCfhMessageParser() },
            {
                ids.Incoming(MessageEvent.GetCfhMyReportStatusMessageEvent),
                new GetCfhMyReportStatusMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetMySanctionStatusMessageEvent),
                new GetMySanctionStatusMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ChatReviewGuideDecidesOnOfferMessageEvent),
                new ChatReviewGuideDecidesOnOfferMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ChatReviewGuideDetachedMessageEvent),
                new ChatReviewGuideDetachedMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ChatReviewGuideVoteMessageEvent),
                new ChatReviewGuideVoteMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ChatReviewSessionCreateMessageEvent),
                new ChatReviewSessionCreateMessageParser()
            },
            {
                ids.Incoming(MessageEvent.DeletePendingCallsForHelpMessageEvent),
                new DeletePendingCallsForHelpMessageParser()
            },
            //{ ids.Incoming(MessageEvent.GetCfhStatusMessageEvent), new GetCfhStatusMessageParser() },
            {
                ids.Incoming(MessageEvent.GetGuideReportingStatusMessageEvent),
                new GetGuideReportingStatusMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetPendingCallsForHelpMessageEvent),
                new GetPendingCallsForHelpMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetQuizQuestionsMessageEvent),
                new GetQuizQuestionsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GuideSessionCreateMessageEvent),
                new GuideSessionCreateMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GuideSessionFeedbackMessageEvent),
                new GuideSessionFeedbackMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GuideSessionGetRequesterRoomMessageEvent),
                new GuideSessionGetRequesterRoomMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GuideSessionGuideDecidesMessageEvent),
                new GuideSessionGuideDecidesMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GuideSessionInviteRequesterMessageEvent),
                new GuideSessionInviteRequesterMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GuideSessionIsTypingMessageEvent),
                new GuideSessionIsTypingMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GuideSessionMessageMessageEvent),
                new GuideSessionMessageMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GuideSessionOnDutyUpdateMessageEvent),
                new GuideSessionOnDutyUpdateMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GuideSessionReportMessageEvent),
                new GuideSessionReportMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GuideSessionRequesterCancelsMessageEvent),
                new GuideSessionRequesterCancelsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GuideSessionResolvedMessageEvent),
                new GuideSessionResolvedMessageParser()
            },
            {
                ids.Incoming(MessageEvent.PostQuizAnswersMessageEvent),
                new PostQuizAnswersMessageParser()
            },
            #endregion

            #region Hotlooks
            { ids.Incoming(MessageEvent.GetHotLooksMessageEvent), new GetHotLooksMessageParser() },
            #endregion

            #region Inventory

            #region Inventory Achievements
            {
                ids.Incoming(MessageEvent.GetAchievementsMessageEvent),
                new GetAchievementsMessageParser()
            },
            #endregion

            #region Inventory Avatar Effects
            {
                ids.Incoming(MessageEvent.AvatarEffectActivatedMessageEvent),
                new AvatarEffectActivatedMessageParser()
            },
            {
                ids.Incoming(MessageEvent.AvatarEffectSelectedMessageEvent),
                new AvatarEffectSelectedMessageParser()
            },
            #endregion

            #region Inventory Badges
            {
                ids.Incoming(MessageEvent.GetBadgePointLimitsMessageEvent),
                new GetBadgePointLimitsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetBadgeInfoMessageEvent),
                new GetBadgeInfoMessageParser()
            },
            { ids.Incoming(MessageEvent.GetBadgesMessageEvent), new GetBadgesMessageParser() },
            {
                ids.Incoming(MessageEvent.GetIsBadgeRequestFulfilledMessageEvent),
                new GetIsBadgeRequestFulfilledMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RequestABadgeMessageEvent),
                new RequestABadgeMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetActivatedBadgesMessageEvent),
                new SetActivatedBadgesMessageParser()
            },
            #endregion

            #region Inventory Bots
            {
                ids.Incoming(MessageEvent.GetBotInventoryMessageEvent),
                new GetBotInventoryMessageParser()
            },
            #endregion

            #region Inventory Furni
            {
                ids.Incoming(MessageEvent.RequestFurniInventoryMessageEvent),
                new RequestFurniInventoryMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RequestFurniInventoryWhenNotInRoomMessageEvent),
                new RequestFurniInventoryWhenNotInRoomMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RequestRoomPropertySetMessageEvent),
                new RequestRoomPropertySetMessageParser()
            },
            // Build 116's By Room tab; the headers are the port's own.
            {
                ids.Incoming(MessageEvent.RequestFurniByRoomMessageEvent),
                new RequestFurniByRoomMessageParser()
            },
            {
                ids.Incoming(MessageEvent.PickUpAllItemsFromRoomMessageEvent),
                new PickUpAllItemsFromRoomMessageParser()
            },
            #endregion

            #region Inventory Pets
            {
                ids.Incoming(MessageEvent.CancelPetBreedingMessageEvent),
                new CancelPetBreedingMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ConfirmPetBreedingMessageEvent),
                new ConfirmPetBreedingMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetPetInventoryMessageEvent),
                new GetPetInventoryMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetPetRetirementPriceMessageEvent),
                new GetPetRetirementPriceMessageParser()
            },
            { ids.Incoming(MessageEvent.RetirePetMessageEvent), new RetirePetMessageParser() },
            { ids.Incoming(MessageEvent.RenamePetMessageEvent), new RenamePetMessageParser() },
            #endregion

            #region Inventory Purse
            {
                ids.Incoming(MessageEvent.GetCreditsInfoMessageEvent),
                new GetCreditsInfoMessageParser()
            },
            #endregion

            #region Inventory Trading
            {
                ids.Incoming(MessageEvent.AcceptTradingMessageEvent),
                new AcceptTradingMessageParser()
            },
            {
                ids.Incoming(MessageEvent.AddItemsToTradeMessageEvent),
                new AddItemsToTradeMessageParser()
            },
            {
                ids.Incoming(MessageEvent.AddItemToTradeMessageEvent),
                new AddItemToTradeMessageParser()
            },
            {
                ids.Incoming(MessageEvent.CloseTradingMessageEvent),
                new CloseTradingMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ConfirmAcceptTradingMessageEvent),
                new ConfirmAcceptTradingMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ConfirmDeclineTradingMessageEvent),
                new ConfirmDeclineTradingMessageParser()
            },
            { ids.Incoming(MessageEvent.OpenTradingMessageEvent), new OpenTradingMessageParser() },
            {
                ids.Incoming(MessageEvent.RemoveItemFromTradeMessageEvent),
                new RemoveItemFromTradeMessageParser()
            },
            { ids.Incoming(MessageEvent.SilverFeeMessageEvent), new SilverFeeMessageParser() },
            {
                ids.Incoming(MessageEvent.UnacceptTradingMessageEvent),
                new UnacceptTradingMessageParser()
            },
            #endregion

            #endregion

            #region Landingview
            {
                ids.Incoming(MessageEvent.CommunityGoalVoteMessageEvent),
                new CommunityGoalVoteMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetPromoArticlesMessageEvent),
                new GetPromoArticlesMessageParser()
            },
            #endregion

            #region Marketplace
            {
                ids.Incoming(MessageEvent.BuyMarketplaceOfferMessageEvent),
                new BuyMarketplaceOfferMessageParser()
            },
            {
                ids.Incoming(MessageEvent.BuyMarketplaceTokensMessageEvent),
                new BuyMarketplaceTokensMessageParser()
            },
            {
                ids.Incoming(MessageEvent.CancelMarketplaceOfferMessageEvent),
                new CancelMarketplaceOfferMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetMarketplaceCanMakeOfferMessageEvent),
                new GetMarketplaceCanMakeOfferMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetMarketplaceConfigurationMessageEvent),
                new GetMarketplaceConfigurationMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetMarketplaceItemStatsMessageEvent),
                new GetMarketplaceItemStatsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetMarketplaceOffersMessageEvent),
                new GetMarketplaceOffersMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetMarketplaceOwnOffersMessageEvent),
                new GetMarketplaceOwnOffersMessageParser()
            },
            { ids.Incoming(MessageEvent.MakeOfferMessageEvent), new MakeOfferMessageParser() },
            {
                ids.Incoming(MessageEvent.RedeemMarketplaceOfferCreditsMessageEvent),
                new RedeemMarketplaceOfferCreditsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.CancelAllMarketplaceOffersMessageEvent),
                new CancelAllMarketplaceOffersMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ClearMarketplaceOwnHistoryMessageEvent),
                new ClearMarketplaceOwnHistoryMessageParser()
            },
            // Build 116's private marketplace; the headers are the port's own.
            {
                ids.Incoming(MessageEvent.MakePrivateMarketplaceOfferMessageEvent),
                new MakePrivateMarketplaceOfferMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetPrivateMarketplaceOffersReceivedMessageEvent),
                new GetPrivateMarketplaceOffersReceivedMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetPrivateMarketplaceOffersSentMessageEvent),
                new GetPrivateMarketplaceOffersSentMessageParser()
            },
            {
                ids.Incoming(MessageEvent.BuyPrivateMarketplaceOfferMessageEvent),
                new BuyPrivateMarketplaceOfferMessageParser()
            },
            {
                ids.Incoming(MessageEvent.CancelPrivateMarketplaceOfferMessageEvent),
                new CancelPrivateMarketplaceOfferMessageParser()
            },
            // Build 128's recall all of the private offers, answered under 7744.
            {
                ids.Incoming(MessageEvent.RecallAllPrivateMarketplaceOffersMessageEvent),
                new CancelAllPrivateMarketplaceOffersMessageParser()
            },
            #endregion

            #region Moderator
            {
                ids.Incoming(MessageEvent.CloseIssueDefaultActionMessageEvent),
                new CloseIssueDefaultActionMessageParser()
            },
            { ids.Incoming(MessageEvent.CloseIssuesMessageEvent), new CloseIssuesMessageParser() },
            {
                ids.Incoming(MessageEvent.DefaultSanctionMessageEvent),
                new DefaultSanctionMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetCfhChatlogMessageEvent),
                new GetCfhChatlogMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetModeratorRoomInfoMessageEvent),
                new GetModeratorRoomInfoMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetModeratorUserInfoMessageEvent),
                new GetModeratorUserInfoMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetRoomChatlogMessageEvent),
                new GetRoomChatlogMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetRoomVisitsMessageEvent),
                new GetRoomVisitsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetUserChatlogMessageEvent),
                new GetUserChatlogMessageParser()
            },
            { ids.Incoming(MessageEvent.ModAlertMessageEvent), new ModAlertMessageParser() },
            { ids.Incoming(MessageEvent.ModBanMessageEvent), new ModBanMessageParser() },
            {
                ids.Incoming(MessageEvent.ModerateRoomMessageEvent),
                new ModerateRoomMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ModeratorActionMessageEvent),
                new ModeratorActionMessageParser()
            },
            { ids.Incoming(MessageEvent.ModKickMessageEvent), new ModKickMessageParser() },
            { ids.Incoming(MessageEvent.ModMessageMessageEvent), new ModMessageMessageParser() },
            { ids.Incoming(MessageEvent.ModMuteMessageEvent), new ModMuteMessageParser() },
            {
                ids.Incoming(MessageEvent.ModToolPreferencesMessageEvent),
                new ModToolPreferencesMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ModToolSanctionMessageEvent),
                new ModToolSanctionMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ModTradingLockMessageEvent),
                new ModTradingLockMessageParser()
            },
            { ids.Incoming(MessageEvent.PickIssuesMessageEvent), new PickIssuesMessageParser() },
            {
                ids.Incoming(MessageEvent.ReleaseIssuesMessageEvent),
                new ReleaseIssuesMessageParser()
            },
            #endregion

            #region Mysterybox
            {
                ids.Incoming(MessageEvent.MysteryBoxWaitingCanceledMessageEvent),
                new MysteryBoxWaitingCanceledMessageParser()
            },
            #endregion

            #region Navigator
            {
                ids.Incoming(MessageEvent.AddFavouriteRoomMessageEvent),
                new AddFavouriteRoomMessageParser()
            },
            { ids.Incoming(MessageEvent.CancelEventMessageEvent), new CancelEventMessageParser() },
            {
                ids.Incoming(MessageEvent.CanCreateRoomMessageEvent),
                new CanCreateRoomMessageParser()
            },
            {
                ids.Incoming(MessageEvent.CompetitionRoomsSearchMessageEvent),
                new CompetitionRoomsSearchMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ConvertGlobalRoomIdMessageEvent),
                new ConvertGlobalRoomIdMessageParser()
            },
            { ids.Incoming(MessageEvent.CreateFlatMessageEvent), new CreateFlatMessageParser() },
            {
                ids.Incoming(MessageEvent.DeleteFavouriteRoomMessageEvent),
                new DeleteFavouriteRoomMessageParser()
            },
            { ids.Incoming(MessageEvent.EditEventMessageEvent), new EditEventMessageParser() },
            {
                ids.Incoming(MessageEvent.ForwardToARandomPromotedRoomMessageEvent),
                new ForwardToARandomPromotedRoomMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ForwardToSomeRoomMessageEvent),
                new ForwardToSomeRoomMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetGuestRoomMessageEvent),
                new GetGuestRoomMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetOfficialRoomsMessageEvent),
                new GetOfficialRoomsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetPopularRoomTagsMessageEvent),
                new GetPopularRoomTagsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetUserEventCatsMessageEvent),
                new GetUserEventCatsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetUserFlatCatsMessageEvent),
                new GetUserFlatCatsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GuildBaseSearchMessageEvent),
                new GuildBaseSearchMessageParser()
            },
            {
                ids.Incoming(MessageEvent.MyFavouriteRoomsSearchMessageEvent),
                new MyFavouriteRoomsSearchMessageParser()
            },
            {
                ids.Incoming(MessageEvent.MyFrequentRoomHistorySearchMessageEvent),
                new MyFrequentRoomHistorySearchMessageParser()
            },
            {
                ids.Incoming(MessageEvent.MyFriendsRoomsSearchMessageEvent),
                new MyFriendsRoomsSearchMessageParser()
            },
            {
                ids.Incoming(MessageEvent.MyGuildBasesSearchMessageEvent),
                new MyGuildBasesSearchMessageParser()
            },
            {
                ids.Incoming(MessageEvent.MyRecommendedRoomsMessageEvent),
                new MyRecommendedRoomsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.MyRoomHistorySearchMessageEvent),
                new MyRoomHistorySearchMessageParser()
            },
            {
                ids.Incoming(MessageEvent.MyRoomRightsSearchMessageEvent),
                new MyRoomRightsSearchMessageParser()
            },
            {
                ids.Incoming(MessageEvent.MyRoomsSearchMessageEvent),
                new MyRoomsSearchMessageParser()
            },
            {
                ids.Incoming(MessageEvent.PopularRoomsSearchMessageEvent),
                new PopularRoomsSearchMessageParser()
            },
            { ids.Incoming(MessageEvent.RateFlatMessageEvent), new RateFlatMessageParser() },
            {
                ids.Incoming(MessageEvent.RemoveOwnRoomRightsRoomMessageEvent),
                new RemoveOwnRoomRightsRoomMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RoomAdEventTabAdClickedMessageEvent),
                new RoomAdEventTabAdClickedMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RoomAdEventTabViewedMessageEvent),
                new RoomAdEventTabViewedMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RoomAdSearchMessageEvent),
                new RoomAdSearchMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RoomsWhereMyFriendsAreSearchMessageEvent),
                new RoomsWhereMyFriendsAreSearchMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RoomsWithHighestScoreSearchMessageEvent),
                new RoomsWithHighestScoreSearchMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RoomTextSearchMessageEvent),
                new RoomTextSearchMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetRoomSessionTagsMessageEvent),
                new SetRoomSessionTagsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ToggleStaffPickMessageEvent),
                new ToggleStaffPickMessageParser()
            },
            {
                ids.Incoming(MessageEvent.UpdateHomeRoomMessageEvent),
                new UpdateHomeRoomMessageParser()
            },
            #endregion

            #region NewNavigator
            {
                ids.Incoming(MessageEvent.NavigatorAddCollapsedCategoryMessageEvent),
                new NavigatorAddCollapsedCategoryMessageParser()
            },
            {
                ids.Incoming(MessageEvent.NavigatorAddSavedSearchMessageEvent),
                new NavigatorAddSavedSearchMessageParser()
            },
            {
                ids.Incoming(MessageEvent.NavigatorDeleteSavedSearchMessageEvent),
                new NavigatorDeleteSavedSearchMessageParser()
            },
            {
                ids.Incoming(MessageEvent.NavigatorRemoveCollapsedCategoryMessageEvent),
                new NavigatorRemoveCollapsedCategoryMessageParser()
            },
            {
                ids.Incoming(MessageEvent.NavigatorSetSearchCodeViewModeMessageEvent),
                new NavigatorSetSearchCodeViewModeMessageParser()
            },
            {
                ids.Incoming(MessageEvent.NewNavigatorInitMessageEvent),
                new NewNavigatorInitMessageParser()
            },
            {
                ids.Incoming(MessageEvent.NewNavigatorSearchMessageEvent),
                new NewNavigatorSearchMessageParser()
            },
            #endregion

            #region Nft
            {
                ids.Incoming(MessageEvent.GetNftCreditsMessageEvent),
                new GetNftCreditsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetSelectedNftWardrobeOutfitMessageEvent),
                new GetSelectedNftWardrobeOutfitMessageParser()
            },
            { ids.Incoming(MessageEvent.GetSilverMessageEvent), new GetSilverMessageParser() },
            {
                ids.Incoming(MessageEvent.GetUserNftWardrobeMessageEvent),
                new GetUserNftWardrobeMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SaveUserNftWardrobeMessageEvent),
                new SaveUserNftWardrobeMessageParser()
            },
            #endregion

            #region Notifications
            {
                ids.Incoming(MessageEvent.ResetUnseenItemIdsMessageEvent),
                new ResetUnseenItemIdsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ResetUnseenItemsMessageEvent),
                new ResetUnseenItemsMessageParser()
            },
            #endregion

            #region Nux
            {
                ids.Incoming(MessageEvent.NewUserExperienceGetGiftsMessageEvent),
                new NewUserExperienceGetGiftsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.NewUserExperienceScriptProceedMessageEvent),
                new NewUserExperienceScriptProceedMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SelectInitialRoomMessageEvent),
                new SelectInitialRoomMessageParser()
            },
            #endregion

            #region Poll
            { ids.Incoming(MessageEvent.PollAnswerMessageEvent), new PollAnswerMessageParser() },
            { ids.Incoming(MessageEvent.PollRejectMessageEvent), new PollRejectMessageParser() },
            { ids.Incoming(MessageEvent.PollStartMessageEvent), new PollStartMessageParser() },
            #endregion

            #region Preferences
            {
                ids.Incoming(MessageEvent.AddToCustomFilterMessageEvent),
                new AddToCustomFilterMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetCustomFilterMessageEvent),
                new GetCustomFilterMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RemoveFromCustomFilterMessageEvent),
                new RemoveFromCustomFilterMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetChatPreferencesMessageEvent),
                new SetChatPreferencesMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetChatStylePreferenceMessageEvent),
                new SetChatStylePreferenceMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetIgnoreRoomInvitesMessageEvent),
                new SetIgnoreRoomInvitesMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetNewNavigatorWindowPreferencesMessageEvent),
                new SetNewNavigatorWindowPreferencesMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetRoomCameraPreferencesMessageEvent),
                new SetRoomCameraPreferencesMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetOnlineIndicatorPreferenceMessageEvent),
                new SetOnlineIndicatorPreferenceMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetKeyboardLayoutMessageEvent),
                new SetKeyboardLayoutMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetSoundSettingsMessageEvent),
                new SetSoundSettingsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetDiscordPreferencesMessageEvent),
                new GetDiscordPreferencesMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetDiscordPreferencesMessageEvent),
                new SetDiscordPreferencesMessageParser()
            },
            { ids.Incoming(MessageEvent.SetUIFlagsMessageEvent), new SetUIFlagsMessageParser() },
            #endregion

            #region Quest
            { ids.Incoming(MessageEvent.AcceptQuestMessageEvent), new AcceptQuestMessageParser() },
            {
                ids.Incoming(MessageEvent.ActivateQuestMessageEvent),
                new ActivateQuestMessageParser()
            },
            { ids.Incoming(MessageEvent.CancelQuestMessageEvent), new CancelQuestMessageParser() },
            {
                ids.Incoming(MessageEvent.FriendRequestQuestCompleteMessageEvent),
                new FriendRequestQuestCompleteMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetCommunityGoalHallOfFameMessageEvent),
                new GetCommunityGoalHallOfFameMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetCommunityGoalProgressMessageEvent),
                new GetCommunityGoalProgressMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetConcurrentUsersGoalProgressMessageEvent),
                new GetConcurrentUsersGoalProgressMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetConcurrentUsersRewardMessageEvent),
                new GetConcurrentUsersRewardMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetDailyTasksMessageEvent),
                new GetDailyTasksMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ClaimDailyTaskMessageEvent),
                new ClaimDailyTaskMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ClaimRewardTrackPrizeMessageEvent),
                new ClaimRewardTrackPrizeMessageParser()
            },
            {
                ids.Incoming(MessageEvent.PurchaseRewardTrackPremiumMessageEvent),
                new PurchaseRewardTrackPremiumMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetDailyQuestMessageEvent),
                new GetDailyQuestMessageParser()
            },
            { ids.Incoming(MessageEvent.GetQuestsMessageEvent), new GetQuestsMessageParser() },
            {
                ids.Incoming(MessageEvent.GetSeasonalQuestsOnlyMessageEvent),
                new GetSeasonalQuestsOnlyMessageParser()
            },
            {
                ids.Incoming(MessageEvent.OpenQuestTrackerMessageEvent),
                new OpenQuestTrackerMessageParser()
            },
            { ids.Incoming(MessageEvent.RejectQuestMessageEvent), new RejectQuestMessageParser() },
            {
                ids.Incoming(MessageEvent.StartCampaignMessageEvent),
                new StartCampaignMessageParser()
            },
            #endregion

            #region Recycler
            {
                ids.Incoming(MessageEvent.GetRecyclerPrizesMessageEvent),
                new GetRecyclerPrizesMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetRecyclerStatusMessageEvent),
                new GetRecyclerStatusMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RecycleItemsMessageEvent),
                new RecycleItemsMessageParser()
            },
            #endregion

            #region Register
            {
                ids.Incoming(MessageEvent.UpdateFigureDataMessageEvent),
                new UpdateFigureDataMessageParser()
            },
            #endregion

            #region Room

            #region Room Action
            {
                ids.Incoming(MessageEvent.AmbassadorAlertMessageEvent),
                new AmbassadorAlertMessageParser()
            },
            {
                ids.Incoming(MessageEvent.AssignRightsMessageEvent),
                new AssignRightsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.BanUserWithDurationMessageEvent),
                new BanUserWithDurationMessageParser()
            },
            { ids.Incoming(MessageEvent.KickUserMessageEvent), new KickUserMessageParser() },
            { ids.Incoming(MessageEvent.LetUserInMessageEvent), new LetUserInMessageParser() },
            {
                ids.Incoming(MessageEvent.MuteAllInRoomMessageEvent),
                new MuteAllInRoomMessageParser()
            },
            { ids.Incoming(MessageEvent.MuteUserMessageEvent), new MuteUserMessageParser() },
            {
                ids.Incoming(MessageEvent.RemoveAllRightsMessageEvent),
                new RemoveAllRightsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RemoveRightsMessageEvent),
                new RemoveRightsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.UnbanUserFromRoomMessageEvent),
                new UnbanUserFromRoomMessageParser()
            },
            { ids.Incoming(MessageEvent.UnmuteUserMessageEvent), new UnmuteUserMessageParser() },
            #endregion

            #region Room Avatar
            {
                ids.Incoming(MessageEvent.AvatarExpressionMessageEvent),
                new AvatarExpressionMessageParser()
            },
            { ids.Incoming(MessageEvent.ChangeMottoMessageEvent), new ChangeMottoMessageParser() },
            {
                ids.Incoming(MessageEvent.ChangePostureMessageEvent),
                new ChangePostureMessageParser()
            },
            {
                ids.Incoming(MessageEvent.CustomizeAvatarWithFurniMessageEvent),
                new CustomizeAvatarWithFurniMessageParser()
            },
            { ids.Incoming(MessageEvent.DanceMessageEvent), new DanceMessageParser() },
            {
                ids.Incoming(MessageEvent.DropCarryItemMessageEvent),
                new DropCarryItemMessageParser()
            },
            { ids.Incoming(MessageEvent.LookToMessageEvent), new LookToMessageParser() },
            {
                ids.Incoming(MessageEvent.PassCarryItemMessageEvent),
                new PassCarryItemMessageParser()
            },
            {
                ids.Incoming(MessageEvent.PassCarryItemToPetMessageEvent),
                new PassCarryItemToPetMessageParser()
            },
            { ids.Incoming(MessageEvent.SignMessageEvent), new SignMessageParser() },
            { ids.Incoming(MessageEvent.TurnToMessageEvent), new TurnToMessageParser() },
            #endregion

            #region Room Bots
            { ids.Incoming(MessageEvent.CommandBotMessageEvent), new CommandBotMessageParser() },
            {
                ids.Incoming(MessageEvent.GetBotCommandConfigurationDataMessageEvent),
                new GetBotCommandConfigurationDataMessageParser()
            },
            #endregion

            #region Room Chat
            {
                ids.Incoming(MessageEvent.CancelTypingMessageEvent),
                new CancelTypingMessageParser()
            },
            { ids.Incoming(MessageEvent.ChatMessageEvent), new ChatMessageParser() },
            { ids.Incoming(MessageEvent.ShoutMessageEvent), new ShoutMessageParser() },
            { ids.Incoming(MessageEvent.StartTypingMessageEvent), new StartTypingMessageParser() },
            { ids.Incoming(MessageEvent.WhisperMessageEvent), new WhisperMessageParser() },
            #endregion

            #region Room Engine
            {
                ids.Incoming(MessageEvent.ClickCharacterMessageEvent),
                new ClickCharacterMessageParser()
            },
            { ids.Incoming(MessageEvent.ClickFurniMessageEvent), new ClickFurniMessageParser() },
            {
                ids.Incoming(MessageEvent.GetFurnitureAliasesMessageEvent),
                new GetFurnitureAliasesMessageParser()
            },
            { ids.Incoming(MessageEvent.GetItemDataMessageEvent), new GetItemDataMessageParser() },
            {
                ids.Incoming(MessageEvent.GetPetCommandsMessageEvent),
                new GetPetCommandsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GiveSupplementToPetMessageEvent),
                new GiveSupplementToPetMessageParser()
            },
            { ids.Incoming(MessageEvent.MountPetMessageEvent), new MountPetMessageParser() },
            { ids.Incoming(MessageEvent.MoveAvatarMessageEvent), new MoveAvatarMessageParser() },
            { ids.Incoming(MessageEvent.MoveObjectMessageEvent), new MoveObjectMessageParser() },
            { ids.Incoming(MessageEvent.MovePetMessageEvent), new MovePetMessageParser() },
            {
                ids.Incoming(MessageEvent.MoveEntityInFlatMessageEvent),
                new MoveEntityInFlatMessageParser()
            },
            { ids.Incoming(MessageEvent.HarvestPetMessageEvent), new HarvestPetMessageParser() },
            {
                ids.Incoming(MessageEvent.CompostPlantMessageEvent),
                new CompostPlantMessageParser()
            },
            {
                ids.Incoming(MessageEvent.MoveWallItemMessageEvent),
                new MoveWallItemMessageParser()
            },
            {
                ids.Incoming(MessageEvent.PickupObjectMessageEvent),
                new PickupObjectMessageParser()
            },
            { ids.Incoming(MessageEvent.PlaceBotMessageEvent), new PlaceBotMessageParser() },
            { ids.Incoming(MessageEvent.PlaceObjectMessageEvent), new PlaceObjectMessageParser() },
            { ids.Incoming(MessageEvent.PlacePetMessageEvent), new PlacePetMessageParser() },
            {
                ids.Incoming(MessageEvent.RemoveBotFromFlatMessageEvent),
                new RemoveBotFromFlatMessageParser()
            },
            { ids.Incoming(MessageEvent.RemoveItemMessageEvent), new RemoveItemMessageParser() },
            {
                ids.Incoming(MessageEvent.RemovePetFromFlatMessageEvent),
                new RemovePetFromFlatMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RemoveSaddleFromPetMessageEvent),
                new RemoveSaddleFromPetMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetClothingChangeDataMessageEvent),
                new SetClothingChangeDataMessageParser()
            },
            { ids.Incoming(MessageEvent.SetItemDataMessageEvent), new SetItemDataMessageParser() },
            {
                ids.Incoming(MessageEvent.SetObjectDataMessageEvent),
                new SetObjectDataMessageParser()
            },
            {
                ids.Incoming(MessageEvent.TogglePetBreedingPermissionMessageEvent),
                new TogglePetBreedingPermissionMessageParser()
            },
            {
                ids.Incoming(MessageEvent.TogglePetRidingPermissionMessageEvent),
                new TogglePetRidingPermissionMessageParser()
            },
            {
                ids.Incoming(MessageEvent.UseFurnitureMessageEvent),
                new UseFurnitureMessageParser()
            },
            { ids.Incoming(MessageEvent.UseWallItemMessageEvent), new UseWallItemMessageParser() },
            #endregion

            #region Room Furniture
            {
                ids.Incoming(MessageEvent.AddSpamWallPostItMessageEvent),
                new AddSpamWallPostItMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ControlYoutubeDisplayPlaybackMessageEvent),
                new ControlYoutubeDisplayPlaybackMessageParser()
            },
            {
                ids.Incoming(MessageEvent.CreditFurniRedeemMessageEvent),
                new CreditFurniRedeemMessageParser()
            },
            { ids.Incoming(MessageEvent.DiceOffMessageEvent), new DiceOffMessageParser() },
            {
                ids.Incoming(MessageEvent.EnterOneWayDoorMessageEvent),
                new EnterOneWayDoorMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ExtendRentOrBuyoutFurniMessageEvent),
                new ExtendRentOrBuyoutFurniMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ExtendRentOrBuyoutStripItemMessageEvent),
                new ExtendRentOrBuyoutStripItemMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetGuildFurniContextMenuInfoMessageEvent),
                new GetGuildFurniContextMenuInfoMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetRentOrBuyoutOfferMessageEvent),
                new GetRentOrBuyoutOfferMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetYoutubeDisplayStatusMessageEvent),
                new GetYoutubeDisplayStatusMessageParser()
            },
            {
                ids.Incoming(MessageEvent.OpenMysteryTrophyMessageEvent),
                new OpenMysteryTrophyMessageParser()
            },
            {
                ids.Incoming(MessageEvent.OpenPetPackageMessageEvent),
                new OpenPetPackageMessageParser()
            },
            { ids.Incoming(MessageEvent.PlacePostItMessageEvent), new PlacePostItMessageParser() },
            { ids.Incoming(MessageEvent.PresentOpenMessageEvent), new PresentOpenMessageParser() },
            {
                ids.Incoming(MessageEvent.RentableSpaceCancelRentMessageEvent),
                new RentableSpaceCancelRentMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RentableSpaceRentMessageEvent),
                new RentableSpaceRentMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RentableSpaceStatusMessageEvent),
                new RentableSpaceStatusMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RoomDimmerChangeStateMessageEvent),
                new RoomDimmerChangeStateMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RoomDimmerGetPresetsMessageEvent),
                new RoomDimmerGetPresetsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RoomDimmerSavePresetMessageEvent),
                new RoomDimmerSavePresetMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetAreaHideDataMessageEvent),
                new SetAreaHideDataMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetCustomStackingHeightMessageEvent),
                new SetCustomStackingHeightMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetAdjacentCustomStackingHeightMessageEvent),
                new SetAdjacentCustomStackingHeightMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetMannequinFigureMessageEvent),
                new SetMannequinFigureMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetMannequinNameMessageEvent),
                new SetMannequinNameMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RecolorFurnitureMessageEvent),
                new RecolorFurnitureMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetRandomStateMessageEvent),
                new SetRandomStateMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetRoomBackgroundColorDataMessageEvent),
                new SetRoomBackgroundColorDataMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetYoutubeDisplayPlaylistMessageEvent),
                new SetYoutubeDisplayPlaylistMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SpinWheelOfFortuneMessageEvent),
                new SpinWheelOfFortuneMessageParser()
            },
            { ids.Incoming(MessageEvent.ThrowDiceMessageEvent), new ThrowDiceMessageParser() },
            {
                ids.Incoming(MessageEvent.RelinkTeleportMessageEvent),
                new RelinkTeleportMessageParser()
            },
            #endregion

            #region Room Layout
            {
                ids.Incoming(MessageEvent.GetOccupiedTilesMessageEvent),
                new GetOccupiedTilesMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetRoomEntryTileMessageEvent),
                new GetRoomEntryTileMessageParser()
            },
            {
                ids.Incoming(MessageEvent.UpdateFloorPropertiesMessageEvent),
                new UpdateFloorPropertiesMessageParser()
            },
            #endregion

            #region Room Pets
            { ids.Incoming(MessageEvent.BreedPetsMessageEvent), new BreedPetsMessageParser() },
            {
                ids.Incoming(MessageEvent.CustomizePetWithFurniMessageEvent),
                new CustomizePetWithFurniMessageParser()
            },
            { ids.Incoming(MessageEvent.GetPetInfoMessageEvent), new GetPetInfoMessageParser() },
            { ids.Incoming(MessageEvent.PetSelectedMessageEvent), new PetSelectedMessageParser() },
            { ids.Incoming(MessageEvent.RespectPetMessageEvent), new RespectPetMessageParser() },
            #endregion

            #region Room Session
            { ids.Incoming(MessageEvent.ChangeQueueMessageEvent), new ChangeQueueMessageParser() },
            {
                ids.Incoming(MessageEvent.OpenFlatConnectionMessageEvent),
                new OpenFlatConnectionMessageParser()
            },
            { ids.Incoming(MessageEvent.QuitMessageEvent), new QuitMessageParser() },
            #endregion

            #endregion

            #region Roomdirectory
            {
                ids.Incoming(MessageEvent.RoomNetworkOpenConnectionMessageEvent),
                new RoomNetworkOpenConnectionMessageParser()
            },
            #endregion

            #region RoomSettings
            { ids.Incoming(MessageEvent.DeleteRoomMessageEvent), new DeleteRoomMessageParser() },
            {
                ids.Incoming(MessageEvent.GetBannedUsersFromRoomMessageEvent),
                new GetBannedUsersFromRoomMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetCustomRoomFilterMessageEvent),
                new GetCustomRoomFilterMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetFlatControllersMessageEvent),
                new GetFlatControllersMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetRoomSettingsMessageEvent),
                new GetRoomSettingsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetRaidProtectionSettingsMessageEvent),
                new GetRaidProtectionSettingsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SaveRaidProtectionSettingsMessageEvent),
                new SaveRaidProtectionSettingsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SaveRoomSettingsMessageEvent),
                new SaveRoomSettingsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.UpdateRoomCategoryAndTradeSettingsMessageEvent),
                new UpdateRoomCategoryAndTradeSettingsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.UpdateRoomFilterMessageEvent),
                new UpdateRoomFilterMessageParser()
            },
            #endregion

            #region Sound
            {
                ids.Incoming(MessageEvent.AddJukeboxDiskMessageEvent),
                new AddJukeboxDiskMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetJukeboxPlayListMessageEvent),
                new GetJukeboxPlayListMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetNowPlayingMessageEvent),
                new GetNowPlayingMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetOfficialSongIdMessageEvent),
                new GetOfficialSongIdMessageParser()
            },
            { ids.Incoming(MessageEvent.GetSongInfoMessageEvent), new GetSongInfoMessageParser() },
            {
                ids.Incoming(MessageEvent.GetSoundMachinePlayListMessageEvent),
                new GetSoundMachinePlayListMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetSoundSettingsMessageEvent),
                new GetSoundSettingsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetUserSongDisksMessageEvent),
                new GetUserSongDisksMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RemoveJukeboxDiskMessageEvent),
                new RemoveJukeboxDiskMessageParser()
            },
            #endregion

            #region Talent
            {
                ids.Incoming(MessageEvent.GetTalentTrackLevelMessageEvent),
                new GetTalentTrackLevelMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetTalentTrackMessageEvent),
                new GetTalentTrackMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GuideAdvertisementReadMessageEvent),
                new GuideAdvertisementReadMessageParser()
            },
            #endregion

            #region Tracking
            { ids.Incoming(MessageEvent.EventLogMessageEvent), new EventLogMessageParser() },
            {
                ids.Incoming(MessageEvent.LagWarningReportMessageEvent),
                new LagWarningReportMessageParser()
            },
            {
                ids.Incoming(MessageEvent.LatencyPingReportMessageEvent),
                new LatencyPingReportMessageParser()
            },
            {
                ids.Incoming(MessageEvent.LatencyPingRequestMessageEvent),
                new LatencyPingRequestMessageParser()
            },
            {
                ids.Incoming(MessageEvent.PerformanceLogMessageEvent),
                new PerformanceLogMessageParser()
            },
            #endregion

            #region Turbo
            {
                ids.Incoming(MessageEvent.TurboClientCapabilitiesMessageEvent),
                new TurboClientCapabilitiesMessageParser()
            },
            {
                ids.Incoming(MessageEvent.TurboCommandSuggestMessageEvent),
                new TurboCommandSuggestMessageParser()
            },
            {
                ids.Incoming(MessageEvent.TurboStarterRoomPictureMessageEvent),
                new TurboStarterRoomPictureMessageParser()
            },
            {
                ids.Incoming(MessageEvent.TurboWebSessionRequestMessageEvent),
                new TurboWebSessionRequestMessageParser()
            },
            {
                ids.Incoming(MessageEvent.TurboClientExtensionReportMessageEvent),
                new TurboClientExtensionReportMessageParser()
            },
            #endregion

            #region Userclassification
            {
                ids.Incoming(MessageEvent.PeerUsersClassificationMessageEvent),
                new PeerUsersClassificationMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RoomUsersClassificationMessageEvent),
                new RoomUsersClassificationMessageParser()
            },
            #endregion

            #region Userdefinedroomevents

            {
                ids.Incoming(MessageEvent.ApplySnapshotMessageEvent),
                new ApplySnapshotMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredClickUserMessageEvent),
                new WiredClickUserMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredGenerateWebApiKeyMessageEvent),
                new WiredGenerateWebApiKeyMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetWiredUiEditorMessageEvent),
                new GetWiredUiEditorMessageParser()
            },
            { ids.Incoming(MessageEvent.SaveWiredUiMessageEvent), new SaveWiredUiMessageParser() },
            {
                ids.Incoming(MessageEvent.WiredUiInputMessageEvent),
                new WiredUiInputMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SkipWiredCinematicMessageEvent),
                new SkipWiredCinematicMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredCinematicSpeechDoneMessageEvent),
                new WiredCinematicSpeechDoneMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredContextMenuSelectMessageEvent),
                new WiredContextMenuSelectMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetFurnitureLabelDataMessageEvent),
                new SetFurnitureLabelDataMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetFurnitureLabelSettingsMessageEvent),
                new SetFurnitureLabelSettingsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SynchronizeSharedAddonsMessageEvent),
                new SynchronizeSharedAddonsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.VariableLeaderboardReplaceSubscriptionMessageEvent),
                new VariableLeaderboardReplaceSubscriptionMessageParser()
            },
            { ids.Incoming(MessageEvent.OpenMessageEvent), new OpenMessageParser() },
            {
                ids.Incoming(MessageEvent.UpdateActionMessageEvent),
                new UpdateActionMessageParser()
            },
            { ids.Incoming(MessageEvent.UpdateAddonMessageEvent), new UpdateAddonMessageParser() },
            {
                ids.Incoming(MessageEvent.UpdateConditionMessageEvent),
                new UpdateConditionMessageParser()
            },
            {
                ids.Incoming(MessageEvent.UpdateSelectorMessageEvent),
                new UpdateSelectorMessageParser()
            },
            {
                ids.Incoming(MessageEvent.UpdateTriggerMessageEvent),
                new UpdateTriggerMessageParser()
            },
            {
                ids.Incoming(MessageEvent.UpdateVariableMessageEvent),
                new UpdateVariableMessageParser()
            },
            #region Userdefinedroomevents Wiredlink
            {
                ids.Incoming(MessageEvent.WiredLinkCreateNetworkMessageEvent),
                new WiredLinkCreateNetworkMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredLinkDeleteNetworkMessageEvent),
                new WiredLinkDeleteNetworkMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredLinkGetConfigurationMessageEvent),
                new WiredLinkGetConfigurationMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredLinkGetConnectionsMessageEvent),
                new WiredLinkGetConnectionsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredLinkRenameNetworkMessageEvent),
                new WiredLinkRenameNetworkMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredLinkSaveConfigurationMessageEvent),
                new WiredLinkSaveConfigurationMessageParser()
            },
            #endregion
            #region Userdefinedroomevents Wiredtrading
            {
                ids.Incoming(MessageEvent.WiredOpenContractMessageEvent),
                new WiredOpenContractMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredUpdateContractMessageEvent),
                new WiredUpdateContractMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SelfDonateItemMessageEvent),
                new SelfDonateItemMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredTradeAddDeleteItemsMessageEvent),
                new WiredTradeAddDeleteItemsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredTradeCancelMessageEvent),
                new WiredTradeCancelMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredTradeConfirmMessageEvent),
                new WiredTradeConfirmMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredTransactionGetChestLogsMessageEvent),
                new WiredTransactionGetChestLogsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredTransactionGetLogDetailsMessageEvent),
                new WiredTransactionGetLogDetailsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredTransactionGetRoomLogsMessageEvent),
                new WiredTransactionGetRoomLogsMessageParser()
            },
            #endregion
            #region Userdefinedroomevents Wiredmenu
            {
                ids.Incoming(MessageEvent.WiredClearErrorLogsMessageEvent),
                new WiredClearErrorLogsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredDeleteAllVariableHoldersMessageEvent),
                new WiredDeleteAllVariableHoldersMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredGetAllVariableHoldersMessageEvent),
                new WiredGetAllVariableHoldersMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredGetAllVariablesDiffsMessageEvent),
                new WiredGetAllVariablesDiffsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredGetAllVariablesHashMessageEvent),
                new WiredGetAllVariablesHashMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredGetErrorLogsMessageEvent),
                new WiredGetErrorLogsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredGetRoomLogsMessageEvent),
                new WiredGetRoomLogsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredGetRoomSettingsMessageEvent),
                new WiredGetRoomSettingsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredGetRoomStatsMessageEvent),
                new WiredGetRoomStatsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredGetVariablesForObjectMessageEvent),
                new WiredGetVariablesForObjectMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredGetUserPermanentVariablesMessageEvent),
                new WiredGetUserPermanentVariablesMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredGetVariableOwnersPageMessageEvent),
                new WiredGetVariableOwnersPageMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredSetObjectVariableValueMessageEvent),
                new WiredSetObjectVariableValueMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredSetPreferencesMessageEvent),
                new WiredSetPreferencesMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredSetRoomSettingsMessageEvent),
                new WiredSetRoomSettingsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredSetUserPermanentVariableMessageEvent),
                new WiredSetUserPermanentVariableMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WiredUpdateRoomMessageEvent),
                new WiredUpdateRoomMessageParser()
            },
            #endregion

            #endregion

            #region Users
            {
                ids.Incoming(MessageEvent.AddAdminRightsToMemberMessageEvent),
                new AddAdminRightsToMemberMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ApproveAllMembershipRequestsMessageEvent),
                new ApproveAllMembershipRequestsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ApproveMembershipRequestMessageEvent),
                new ApproveMembershipRequestMessageParser()
            },
            { ids.Incoming(MessageEvent.ApproveNameMessageEvent), new ApproveNameMessageParser() },
            { ids.Incoming(MessageEvent.ChangeEmailMessageEvent), new ChangeEmailMessageParser() },
            { ids.Incoming(MessageEvent.CreateGuildMessageEvent), new CreateGuildMessageParser() },
            {
                ids.Incoming(MessageEvent.DeactivateGuildMessageEvent),
                new DeactivateGuildMessageParser()
            },
            {
                ids.Incoming(MessageEvent.DeselectFavouriteHabboGroupMessageEvent),
                new DeselectFavouriteHabboGroupMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetEmailStatusMessageEvent),
                new GetEmailStatusMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetExtendedProfileByNameMessageEvent),
                new GetExtendedProfileByNameMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetExtendedProfileMessageEvent),
                new GetExtendedProfileMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetGuildCreationInfoMessageEvent),
                new GetGuildCreationInfoMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetGuildEditInfoMessageEvent),
                new GetGuildEditInfoMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetGuildEditorDataMessageEvent),
                new GetGuildEditorDataMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetGuildMembershipsMessageEvent),
                new GetGuildMembershipsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetGuildMembersMessageEvent),
                new GetGuildMembersMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetHabboGroupBadgesMessageEvent),
                new GetHabboGroupBadgesMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetHabboGroupDetailsMessageEvent),
                new GetHabboGroupDetailsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.BlockListInitMessageEvent),
                new BlockListInitMessageParser()
            },
            { ids.Incoming(MessageEvent.BlockUserMessageEvent), new BlockUserMessageParser() },
            {
                ids.Incoming(MessageEvent.GetIgnoredUsersMessageEvent),
                new GetIgnoredUsersMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetMemberGuildItemCountMessageEvent),
                new GetMemberGuildItemCountMessageParser()
            },
            { ids.Incoming(MessageEvent.GetMOTDMessageEvent), new GetMOTDMessageParser() },
            {
                ids.Incoming(MessageEvent.GetRelationshipStatusInfoMessageEvent),
                new GetRelationshipStatusInfoMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetBadgeLeaderboardMessageEvent),
                new GetBadgeLeaderboardMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetSelectedBadgesMessageEvent),
                new GetSelectedBadgesMessageParser()
            },
            { ids.Incoming(MessageEvent.RespectUserMessageEvent), new RespectUserMessageParser() },
            {
                ids.Incoming(MessageEvent.ReplenishRespectMessageEvent),
                new ReplenishRespectMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetUserNftChatStylesMessageEvent),
                new GetUserNftChatStylesMessageParser()
            },
            { ids.Incoming(MessageEvent.IgnoreUserMessageEvent), new IgnoreUserMessageParser() },
            {
                ids.Incoming(MessageEvent.JoinHabboGroupMessageEvent),
                new JoinHabboGroupMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetGroupsOverviewMessageEvent),
                new GetGroupsOverviewMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RespondGroupInvitationMessageEvent),
                new RespondGroupInvitationMessageParser()
            },
            {
                ids.Incoming(MessageEvent.CancelGroupInvitationMessageEvent),
                new CancelGroupInvitationMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RejectAllGroupInvitationsMessageEvent),
                new RejectAllGroupInvitationsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.GetGroupInvitationModeMessageEvent),
                new GetGroupInvitationModeMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetGroupInvitationModeMessageEvent),
                new SetGroupInvitationModeMessageParser()
            },
            {
                ids.Incoming(MessageEvent.InviteFriendToGroupMessageEvent),
                new InviteFriendToGroupMessageParser()
            },
            {
                ids.Incoming(MessageEvent.InviteRoomUserToGroupMessageEvent),
                new InviteRoomUserToGroupMessageParser()
            },
            { ids.Incoming(MessageEvent.KickMemberMessageEvent), new KickMemberMessageParser() },
            {
                ids.Incoming(MessageEvent.RejectMembershipRequestMessageEvent),
                new RejectMembershipRequestMessageParser()
            },
            {
                ids.Incoming(MessageEvent.RemoveAdminRightsFromMemberMessageEvent),
                new RemoveAdminRightsFromMemberMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ScrGetKickbackInfoMessageEvent),
                new ScrGetKickbackInfoMessageParser()
            },
            {
                ids.Incoming(MessageEvent.ScrGetUserInfoMessageEvent),
                new ScrGetUserInfoMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SelectFavouriteHabboGroupMessageEvent),
                new SelectFavouriteHabboGroupMessageParser()
            },
            {
                ids.Incoming(MessageEvent.UnblockGroupMemberMessageEvent),
                new UnblockGroupMemberMessageParser()
            },
            { ids.Incoming(MessageEvent.UnblockUserMessageEvent), new UnblockUserMessageParser() },
            {
                ids.Incoming(MessageEvent.UnignoreUserMessageEvent),
                new UnignoreUserMessageParser()
            },
            {
                ids.Incoming(MessageEvent.UpdateGuildBadgeMessageEvent),
                new UpdateGuildBadgeMessageParser()
            },
            {
                ids.Incoming(MessageEvent.UpdateGuildColorsMessageEvent),
                new UpdateGuildColorsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.UpdateGuildIdentityMessageEvent),
                new UpdateGuildIdentityMessageParser()
            },
            {
                ids.Incoming(MessageEvent.UpdateGuildSettingsMessageEvent),
                new UpdateGuildSettingsMessageParser()
            },
            #endregion

            #region Vault
            {
                ids.Incoming(MessageEvent.CreditVaultStatusMessageEvent),
                new CreditVaultStatusMessageParser()
            },
            {
                ids.Incoming(MessageEvent.IncomeRewardClaimMessageEvent),
                new IncomeRewardClaimMessageParser()
            },
            {
                ids.Incoming(MessageEvent.IncomeRewardStatusMessageEvent),
                new IncomeRewardStatusMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WithdrawCreditVaultMessageEvent),
                new WithdrawCreditVaultMessageParser()
            },
            { ids.Incoming(MessageEvent.CloseChestMessageEvent), new CloseChestMessageParser() },
            {
                ids.Incoming(MessageEvent.LockAllChestsMessageEvent),
                new LockAllChestsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.OpenChestAndGetContentsMessageEvent),
                new OpenChestAndGetContentsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetChestNotificationPreferencesMessageEvent),
                new SetChestNotificationPreferencesMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetChestOptionsMessageEvent),
                new SetChestOptionsMessageParser()
            },
            {
                ids.Incoming(MessageEvent.SetChestPreferencesMessageEvent),
                new SetChestPreferencesMessageParser()
            },
            {
                ids.Incoming(MessageEvent.StartAddingToChestMessageEvent),
                new StartAddingToChestMessageParser()
            },
            {
                ids.Incoming(MessageEvent.UpgradeChestMessageEvent),
                new UpgradeChestMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WithdrawAllFromChestMessageEvent),
                new WithdrawAllFromChestMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WithdrawCoinsFromChestMessageEvent),
                new WithdrawCoinsFromChestMessageParser()
            },
            {
                ids.Incoming(MessageEvent.WithdrawItemsFromChestMessageEvent),
                new WithdrawItemsFromChestMessageParser()
            },
            #endregion
        }.ToFrozenDictionary();
    #endregion

    #region Outgoing
    // Frozen for the same reason as the parsers.
    public IDictionary<Type, ISerializer> Serializers { get; } =
        new Dictionary<Type, ISerializer>
        {
            #region Advertisement
            {
                typeof(InterstitialMessageComposer),
                new InterstitialMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.InterstitialMessageComposer)
                )
            },
            {
                typeof(RoomAdErrorEventMessageComposer),
                new RoomAdErrorEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RoomAdErrorMessageComposer)
                )
            },
            #endregion

            #region Availability
            {
                typeof(AvailabilityStatusMessageComposer),
                new AvailabilityStatusMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.AvailabilityStatusMessageComposer)
                )
            },
            {
                typeof(InfoHotelClosedMessageComposer),
                new InfoHotelClosedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.InfoHotelClosedMessageComposer)
                )
            },
            {
                typeof(InfoHotelClosingMessageComposer),
                new InfoHotelClosingMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.InfoHotelClosingMessageComposer)
                )
            },
            {
                typeof(LoginFailedHotelClosedMessageComposer),
                new LoginFailedHotelClosedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.LoginFailedHotelClosedMessageComposer)
                )
            },
            {
                typeof(MaintenanceStatusMessageComposer),
                new MaintenanceStatusMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.MaintenanceStatusMessageComposer)
                )
            },
            #endregion

            #region Avatar
            {
                typeof(ChangeUserNameResultMessageComposer),
                new ChangeUserNameResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ChangeUserNameResultMessageComposer)
                )
            },
            {
                typeof(CheckUserNameResultMessageComposer),
                new CheckUserNameResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CheckUserNameResultMessageComposer)
                )
            },
            // Build 116's paid name change; the headers are the port's own.
            {
                typeof(PaidNameChangeOfferMessageComposer),
                new PaidNameChangeOfferMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PaidNameChangeOfferMessageComposer)
                )
            },
            {
                typeof(ReservedNamesMessageComposer),
                new ReservedNamesMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ReservedNamesMessageComposer)
                )
            },
            {
                typeof(PaidNameChangeResultMessageComposer),
                new PaidNameChangeResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PaidNameChangeResultMessageComposer)
                )
            },
            // Build 153's avatar switcher; the headers are the port's own.
            {
                typeof(AvatarListMessageComposer),
                new AvatarListMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.AvatarListMessageComposer)
                )
            },
            {
                typeof(CreateAvatarResultMessageComposer),
                new CreateAvatarResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CreateAvatarResultMessageComposer)
                )
            },
            {
                typeof(SwitchAvatarResultMessageComposer),
                new SwitchAvatarResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.SwitchAvatarResultMessageComposer)
                )
            },
            {
                typeof(AvatarManagementStateMessageComposer),
                new AvatarManagementStateMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.AvatarManagementStateMessageComposer)
                )
            },
            {
                typeof(FigureUpdateEventMessageComposer),
                new FigureUpdateEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.FigureUpdateMessageComposer)
                )
            },
            {
                typeof(WardrobeMessageComposer),
                new WardrobeMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WardrobeMessageComposer)
                )
            },
            #endregion

            #region Callforhelp
            {
                typeof(CfhSanctionMessageComposer),
                new CfhSanctionMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CfhSanctionMessageComposer)
                )
            },
            {
                typeof(CfhTopicsInitMessageComposer),
                new CfhTopicsInitMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CfhTopicsInitMessageComposer)
                )
            },
            {
                typeof(MyCfhReportStatusMessageComposer),
                new MyCfhReportStatusMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.MyCfhReportStatusMessageComposer)
                )
            },
            {
                typeof(SanctionStatusEventMessageComposer),
                new SanctionStatusEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.SanctionStatusMessageComposer)
                )
            },
            #endregion

            #region Camera
            {
                typeof(CameraPublishStatusMessageComposer),
                new CameraPublishStatusMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CameraPublishStatusMessageComposer)
                )
            },
            {
                typeof(CameraPurchaseOKMessageComposer),
                new CameraPurchaseOKMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CameraPurchaseOKMessageComposer)
                )
            },
            {
                typeof(CameraStorageUrlMessageComposer),
                new CameraStorageUrlMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CameraStorageUrlMessageComposer)
                )
            },
            {
                typeof(CompetitionStatusMessageComposer),
                new CompetitionStatusMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CompetitionStatusMessageComposer)
                )
            },
            {
                typeof(InitCameraMessageComposer),
                new InitCameraMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.InitCameraMessageComposer)
                )
            },
            {
                typeof(ThumbnailStatusMessageComposer),
                new ThumbnailStatusMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ThumbnailStatusMessageComposer)
                )
            },
            #endregion

            #region Campaign
            {
                typeof(CampaignCalendarDataMessageComposer),
                new CampaignCalendarDataMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CampaignCalendarDataMessageComposer)
                )
            },
            #endregion

            #region Catalog
            {
                typeof(BonusRareInfoMessageComposer),
                new BonusRareInfoMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.BonusRareInfoMessageComposer)
                )
            },
            {
                typeof(BuildersClubFurniCountMessageComposer),
                new BuildersClubFurniCountMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.BuildersClubFurniCountMessageComposer)
                )
            },
            {
                typeof(BuildersClubSubscriptionStatusMessageComposer),
                new BuildersClubSubscriptionStatusMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.BuildersClubSubscriptionStatusMessageComposer)
                )
            },
            {
                typeof(BundleDiscountRulesetMessageComposer),
                new BundleDiscountRulesetMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.BundleDiscountRulesetMessageComposer)
                )
            },
            {
                typeof(CatalogIndexMessageComposer),
                new CatalogIndexMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CatalogIndexMessageComposer)
                )
            },
            {
                typeof(CatalogPageMessageComposer),
                new CatalogPageMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CatalogPageMessageComposer)
                )
            },
            {
                typeof(CatalogPageWithEarliestExpiryMessageComposer),
                new CatalogPageWithEarliestExpiryMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CatalogPageWithEarliestExpiryMessageComposer)
                )
            },
            {
                typeof(CatalogPublishedMessageComposer),
                new CatalogPublishedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CatalogPublishedMessageComposer)
                )
            },
            {
                typeof(IsOfferGiftableMessageComposer),
                new IsOfferGiftableMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.IsOfferGiftableMessageComposer)
                )
            },
            {
                typeof(HasClaimedProductResponseMessageComposer),
                new HasClaimedProductResponseMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.HasClaimedProductResponseMessageComposer)
                )
            },
            {
                typeof(ClaimProductResultMessageComposer),
                new ClaimProductResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ClaimProductResultMessageComposer)
                )
            },
            {
                typeof(ClubGiftInfoEventMessageComposer),
                new ClubGiftInfoEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ClubGiftInfoMessageComposer)
                )
            },
            {
                typeof(ClubGiftSelectedEventMessageComposer),
                new ClubGiftSelectedEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ClubGiftSelectedMessageComposer)
                )
            },
            {
                typeof(GiftReceiverNotFoundEventMessageComposer),
                new GiftReceiverNotFoundEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GiftReceiverNotFoundMessageComposer)
                )
            },
            {
                typeof(GiftWrappingConfigurationEventMessageComposer),
                new GiftWrappingConfigurationEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GiftWrappingConfigurationMessageComposer)
                )
            },
            {
                typeof(HabboClubExtendOfferMessageComposer),
                new HabboClubExtendOfferMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.HabboClubExtendOfferMessageComposer)
                )
            },
            {
                typeof(HabboClubOffersMessageComposer),
                new HabboClubOffersMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.HabboClubOffersMessageComposer)
                )
            },
            {
                typeof(LimitedEditionSoldOutEventMessageComposer),
                new LimitedEditionSoldOutEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.LimitedEditionSoldOutMessageComposer)
                )
            },
            {
                typeof(LimitedOfferAppearingNextMessageComposer),
                new LimitedOfferAppearingNextMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.LimitedOfferAppearingNextMessageComposer)
                )
            },
            {
                typeof(NotEnoughBalanceMessageComposer),
                new NotEnoughBalanceMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.NotEnoughBalanceMessageComposer)
                )
            },
            {
                typeof(ProductOfferEventMessageComposer),
                new ProductOfferEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ProductOfferMessageComposer)
                )
            },
            {
                typeof(PurchaseErrorMessageComposer),
                new PurchaseErrorMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PurchaseErrorMessageComposer)
                )
            },
            {
                typeof(PurchaseNotAllowedMessageComposer),
                new PurchaseNotAllowedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PurchaseNotAllowedMessageComposer)
                )
            },
            {
                typeof(PurchaseOKMessageComposer),
                new PurchaseOKMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PurchaseOKMessageComposer)
                )
            },
            {
                typeof(RoomAdPurchaseInfoEventMessageComposer),
                new RoomAdPurchaseInfoEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RoomAdPurchaseInfoMessageComposer)
                )
            },
            {
                typeof(SeasonalCalendarDailyOfferMessageComposer),
                new SeasonalCalendarDailyOfferMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.SeasonalCalendarDailyOfferMessageComposer)
                )
            },
            {
                typeof(SellablePetPalettesMessageComposer),
                new SellablePetPalettesMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.SellablePetPalettesMessageComposer)
                )
            },
            {
                typeof(SnowWarGameTokensMessageMessageComposer),
                new SnowWarGameTokensMessageMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.SnowWarGameTokensMessageComposer)
                )
            },
            {
                typeof(TargetedOfferEventMessageComposer),
                new TargetedOfferEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.TargetedOfferMessageComposer)
                )
            },
            {
                typeof(TargetedOfferNotFoundEventMessageComposer),
                new TargetedOfferNotFoundEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.TargetedOfferNotFoundMessageComposer)
                )
            },
            {
                typeof(VoucherRedeemErrorMessageComposer),
                new VoucherRedeemErrorMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.VoucherRedeemErrorMessageComposer)
                )
            },
            {
                typeof(VoucherRedeemOkMessageComposer),
                new VoucherRedeemOkMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.VoucherRedeemOkMessageComposer)
                )
            },
            #endregion

            #region Collectibles
            {
                typeof(CollectableMintableItemTypesMessageComposer),
                new CollectableMintableItemTypesMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CollectableMintableItemTypesMessageComposer)
                )
            },
            {
                typeof(CollectibleMintableItemResultMessageComposer),
                new CollectibleMintableItemResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CollectibleMintableItemResultMessageComposer)
                )
            },
            {
                typeof(CollectibleMintingEnabledMessageComposer),
                new CollectibleMintingEnabledMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CollectibleMintingEnabledMessageComposer)
                )
            },
            {
                typeof(CollectibleMintTokenCountMessageComposer),
                new CollectibleMintTokenCountMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CollectibleMintTokenCountMessageComposer)
                )
            },
            {
                typeof(CollectibleMintTokenOffersMessageComposer),
                new CollectibleMintTokenOffersMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CollectibleMintTokenOffersMessageComposer)
                )
            },
            {
                typeof(CollectibleWalletAddressesMessageComposer),
                new CollectibleWalletAddressesMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CollectibleWalletAddressesMessageComposer)
                )
            },
            {
                typeof(EmeraldBalanceMessageComposer),
                new EmeraldBalanceMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.EmeraldBalanceMessageComposer)
                )
            },
            {
                typeof(NftBonusItemClaimResultMessageComposer),
                new NftBonusItemClaimResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.NftBonusItemClaimResultMessageComposer)
                )
            },
            {
                typeof(NftClaimsMessageComposer),
                new NftClaimsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.NftClaimsMessageComposer)
                )
            },
            {
                typeof(NftCollectionsMessageComposer),
                new NftCollectionsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.NftCollectionsMessageComposer)
                )
            },
            {
                typeof(NftCollectionsScoreMessageComposer),
                new NftCollectionsScoreMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.NftCollectionsScoreMessageComposer)
                )
            },
            {
                typeof(NftStoreOffersMessageComposer),
                new NftStoreOffersMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.NftStoreOffersMessageComposer)
                )
            },
            {
                typeof(NftRewardItemClaimResultMessageComposer),
                new NftRewardItemClaimResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.NftRewardItemClaimResultMessageComposer)
                )
            },
            {
                typeof(NftTransferAssetsResultMessageComposer),
                new NftTransferAssetsResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.NftTransferAssetsResultMessageComposer)
                )
            },
            {
                typeof(NftTransferFeeMessageComposer),
                new NftTransferFeeMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.NftTransferFeeMessageComposer)
                )
            },
            {
                typeof(SilverBalanceMessageComposer),
                new SilverBalanceMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.SilverBalanceMessageComposer)
                )
            },
            {
                typeof(UserPurchasableChatStyleChangedMessageComposer),
                new UserPurchasableChatStyleChangedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UserPurchasableChatStyleChangedMessageComposer)
                )
            },
            {
                typeof(UserPurchasableChatStylesMessageComposer),
                new UserPurchasableChatStylesMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UserPurchasableChatStylesMessageComposer)
                )
            },
            {
                typeof(UserNftChatStylesMessageComposer),
                new UserNftChatStylesMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UserNftChatStylesMessageComposer)
                )
            },
            {
                typeof(LtdRaffleEnteredMessageComposer),
                new LtdRaffleEnteredMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.LtdRaffleEnteredMessageComposer)
                )
            },
            {
                typeof(LtdRaffleResultMessageComposer),
                new LtdRaffleResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.LtdRaffleResultMessageComposer)
                )
            },
            #endregion

            #region FriendList
            {
                typeof(AcceptFriendResultMessageComposer),
                new AcceptFriendResultMessageSerializer(
                    ids.Outgoing(MessageComposer.AcceptFriendResultMessageComposer)
                )
            },
            {
                typeof(ConsoleMessageHistoryMessageComposer),
                new ConsoleMessageHistoryMessageSerializer(
                    ids.Outgoing(MessageComposer.ConsoleMessageHistoryMessageComposer)
                )
            },
            {
                typeof(FollowFriendFailedMessageComposer),
                new FollowFriendFailedMessageSerializer(
                    ids.Outgoing(MessageComposer.FollowFriendFailedMessageComposer)
                )
            },
            {
                typeof(FriendListFragmentMessageComposer),
                new FriendListFragmentMessageSerializer(
                    ids.Outgoing(MessageComposer.FriendListFragmentMessageComposer)
                )
            },
            {
                typeof(FriendListUpdateMessageComposer),
                new FriendListUpdateMessageSerializer(
                    ids.Outgoing(MessageComposer.FriendListUpdateMessageComposer)
                )
            },
            {
                typeof(FriendNotificationMessageComposer),
                new FriendNotificationMessageSerializer(
                    ids.Outgoing(MessageComposer.FriendNotificationMessageComposer)
                )
            },
            {
                typeof(FriendRequestsMessageComposer),
                new FriendRequestsMessageSerializer(
                    ids.Outgoing(MessageComposer.FriendRequestsMessageComposer)
                )
            },
            {
                typeof(HabboSearchResultMessageComposer),
                new HabboSearchResultMessageSerializer(
                    ids.Outgoing(MessageComposer.HabboSearchResultMessageComposer)
                )
            },
            {
                typeof(InstantMessageErrorMessageComposer),
                new InstantMessageErrorMessageSerializer(
                    ids.Outgoing(MessageComposer.InstantMessageErrorMessageComposer)
                )
            },
            {
                typeof(MessengerErrorMessageComposer),
                new MessengerErrorMessageSerializer(
                    ids.Outgoing(MessageComposer.MessengerErrorMessageComposer)
                )
            },
            {
                typeof(MessengerInitMessageComposer),
                new MessengerInitMessageSerializer(
                    ids.Outgoing(MessageComposer.MessengerInitMessageComposer)
                )
            },
            {
                typeof(MiniMailNewMessageComposer),
                new MiniMailNewMessageSerializer(
                    ids.Outgoing(MessageComposer.MiniMailNewMessageComposer)
                )
            },
            {
                typeof(MiniMailUnreadCountMessageComposer),
                new MiniMailUnreadCountMessageSerializer(
                    ids.Outgoing(MessageComposer.MiniMailUnreadCountMessageComposer)
                )
            },
            {
                typeof(NewConsoleMessageMessageComposer),
                new NewConsoleMessageMessageSerializer(
                    ids.Outgoing(MessageComposer.NewConsoleMessageComposer)
                )
            },
            {
                typeof(NewFriendRequestMessageComposer),
                new NewFriendRequestMessageSerializer(
                    ids.Outgoing(MessageComposer.NewFriendRequestMessageComposer)
                )
            },
            {
                typeof(RoomInviteErrorMessageComposer),
                new RoomInviteErrorMessageSerializer(
                    ids.Outgoing(MessageComposer.RoomInviteErrorMessageComposer)
                )
            },
            {
                typeof(RoomInviteMessageComposer),
                new RoomInviteMessageSerializer(
                    ids.Outgoing(MessageComposer.RoomInviteMessageComposer)
                )
            },
            {
                typeof(FindFriendsProcessResultMessageComposer),
                new FindFriendsProcessResultMessageSerializer(
                    ids.Outgoing(MessageComposer.FindFriendsProcessResultMessageComposer)
                )
            },
            #endregion

            #region Groupforums
            {
                typeof(UnreadForumsCountMessageComposer),
                new UnreadForumsCountMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UnreadForumsCountMessageComposer)
                )
            },
            #endregion

            #region Inventory

            #region Inventory Achievements
            {
                typeof(AchievementEventMessageComposer),
                new AchievementEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.AchievementMessageComposer)
                )
            },
            {
                typeof(AchievementsEventMessageComposer),
                new AchievementsEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.AchievementsMessageComposer)
                )
            },
            {
                typeof(AchievementsScoreEventMessageComposer),
                new AchievementsScoreEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.AchievementsScoreMessageComposer)
                )
            },
            #endregion

            #region Inventory Avatareffect
            {
                typeof(AvatarEffectActivatedMessageComposer),
                new AvatarEffectActivatedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.AvatarEffectActivatedMessageComposer)
                )
            },
            {
                typeof(AvatarEffectAddedMessageComposer),
                new AvatarEffectAddedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.AvatarEffectAddedMessageComposer)
                )
            },
            {
                typeof(AvatarEffectExpiredMessageComposer),
                new AvatarEffectExpiredMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.AvatarEffectExpiredMessageComposer)
                )
            },
            {
                typeof(AvatarEffectSelectedMessageComposer),
                new AvatarEffectSelectedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.AvatarEffectSelectedMessageComposer)
                )
            },
            {
                typeof(AvatarEffectsMessageComposer),
                new AvatarEffectsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.AvatarEffectsMessageComposer)
                )
            },
            #endregion

            #region Inventory Badges
            {
                typeof(BadgeInfoMessageComposer),
                new BadgeInfoMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.BadgeInfoMessageComposer)
                )
            },
            {
                typeof(BadgePointLimitsEventMessageComposer),
                new BadgePointLimitsEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.BadgePointLimitsMessageComposer)
                )
            },
            {
                typeof(BadgeReceivedEventMessageComposer),
                new BadgeReceivedEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.BadgeReceivedMessageComposer)
                )
            },
            {
                typeof(BadgesEventMessageComposer),
                new BadgesEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.BadgesMessageComposer)
                )
            },
            {
                typeof(IsBadgeRequestFulfilledEventMessageComposer),
                new IsBadgeRequestFulfilledEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.IsBadgeRequestFulfilledMessageComposer)
                )
            },
            #endregion

            #region Inventory Bots
            {
                typeof(BotAddedToInventoryEventMessageComposer),
                new BotAddedToInventoryEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.BotAddedToInventoryMessageComposer)
                )
            },
            {
                typeof(BotInventoryEventMessageComposer),
                new BotInventoryEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.BotInventoryMessageComposer)
                )
            },
            {
                typeof(BotRemovedFromInventoryEventMessageComposer),
                new BotRemovedFromInventoryEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.BotRemovedFromInventoryMessageComposer)
                )
            },
            #endregion


            #region Inventory Clothing
            {
                typeof(FigureSetIdsEventMessageComposer),
                new FigureSetIdsEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.FigureSetIdsMessageComposer)
                )
            },
            #endregion

            #region Inventory Furni
            {
                typeof(FurniListAddOrUpdateEventMessageComposer),
                new FurniListAddOrUpdateEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.FurniListAddOrUpdateMessageComposer)
                )
            },
            {
                typeof(FurniListEventMessageComposer),
                new FurniListEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.FurniListMessageComposer)
                )
            },
            {
                typeof(FurniListInvalidateEventMessageComposer),
                new FurniListInvalidateEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.FurniListInvalidateMessageComposer)
                )
            },
            {
                typeof(FurniListRemoveEventMessageComposer),
                new FurniListRemoveEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.FurniListRemoveMessageComposer)
                )
            },
            {
                typeof(FurniListRemoveMultipleEventMessageComposer),
                new FurniListRemoveMultipleEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.FurniListRemoveMultipleMessageComposer)
                )
            },
            {
                typeof(PostItPlacedEventMessageComposer),
                new PostItPlacedEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PostItPlacedMessageComposer)
                )
            },
            // Build 116's By Room tab; the headers are the port's own.
            {
                typeof(FurniByRoomInventoryEventMessageComposer),
                new FurniByRoomInventoryEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.FurniByRoomInventoryMessageComposer)
                )
            },
            {
                typeof(PickUpAllItemsFromRoomResultEventMessageComposer),
                new PickUpAllItemsFromRoomResultEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PickUpAllItemsFromRoomResultMessageComposer)
                )
            },
            #endregion

            #region Inventory Pets
            {
                typeof(ConfirmBreedingRequestEventMessageComposer),
                new ConfirmBreedingRequestEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ConfirmBreedingRequestMessageComposer)
                )
            },
            {
                typeof(ConfirmBreedingResultEventMessageComposer),
                new ConfirmBreedingResultEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ConfirmBreedingResultMessageComposer)
                )
            },
            {
                typeof(GoToBreedingNestFailureEventMessageComposer),
                new GoToBreedingNestFailureEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GoToBreedingNestFailureMessageComposer)
                )
            },
            {
                typeof(NestBreedingSuccessEventMessageComposer),
                new NestBreedingSuccessEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.NestBreedingSuccessMessageComposer)
                )
            },
            {
                typeof(PetAddedToInventoryEventMessageComposer),
                new PetAddedToInventoryEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PetAddedToInventoryMessageComposer)
                )
            },
            {
                typeof(PetBreedingEventMessageComposer),
                new PetBreedingEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PetBreedingMessageComposer)
                )
            },
            {
                typeof(PetInventoryEventMessageComposer),
                new PetInventoryEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PetInventoryMessageComposer)
                )
            },
            {
                typeof(PetReceivedMessageComposer),
                new PetReceivedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PetReceivedMessageComposer)
                )
            },
            {
                typeof(PetRemovedFromInventoryEventMessageComposer),
                new PetRemovedFromInventoryEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PetRemovedFromInventoryMessageComposer)
                )
            },
            {
                typeof(PetRetirementPriceMessageComposer),
                new PetRetirementPriceMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PetRetirementPriceMessageComposer)
                )
            },
            {
                typeof(PetRetirementResultMessageComposer),
                new PetRetirementResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PetRetirementResultMessageComposer)
                )
            },
            {
                typeof(PetRenameResultMessageComposer),
                new PetRenameResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PetRenameResultMessageComposer)
                )
            },
            #endregion

            #region Inventory Purse
            {
                typeof(CreditBalanceEventMessageComposer),
                new CreditBalanceEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CreditBalanceMessageComposer)
                )
            },
            #endregion

            #region Inventory Trading
            {
                typeof(TradeOpenFailedEventPaserMessageComposer),
                new TradeOpenFailedEventPaserMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.TradeOpenFailedMessageComposer)
                )
            },
            {
                typeof(TradeSilverFeeMessageComposer),
                new TradeSilverFeeMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.TradeSilverFeeMessageComposer)
                )
            },
            {
                typeof(TradeSilverSetMessageComposer),
                new TradeSilverSetMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.TradeSilverSetMessageComposer)
                )
            },
            {
                typeof(TradingAcceptEventMessageComposer),
                new TradingAcceptEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.TradingAcceptMessageComposer)
                )
            },
            {
                typeof(TradingCloseEventMessageComposer),
                new TradingCloseEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.TradingCloseMessageComposer)
                )
            },
            {
                typeof(TradingCompletedEventMessageComposer),
                new TradingCompletedEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.TradingCompletedMessageComposer)
                )
            },
            {
                typeof(TradingConfirmationEventMessageComposer),
                new TradingConfirmationEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.TradingConfirmationMessageComposer)
                )
            },
            {
                typeof(TradingItemListEventMessageComposer),
                new TradingItemListEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.TradingItemListMessageComposer)
                )
            },
            {
                typeof(TradingNotOpenEventMessageComposer),
                new TradingNotOpenEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.TradingNotOpenMessageComposer)
                )
            },
            {
                typeof(TradingOpenEventMessageComposer),
                new TradingOpenEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.TradingOpenMessageComposer)
                )
            },
            {
                typeof(TradingOtherNotAllowedEventMessageComposer),
                new TradingOtherNotAllowedEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.TradingOtherNotAllowedMessageComposer)
                )
            },
            {
                typeof(TradingYouAreNotAllowedEventMessageComposer),
                new TradingYouAreNotAllowedEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.TradingYouAreNotAllowedMessageComposer)
                )
            },
            #endregion

            #endregion

            #region Handshake
            {
                typeof(AuthenticationOKMessage),
                new AuthenticationOKMessageSerializer(
                    ids.Outgoing(MessageComposer.AuthenticationOKMessageComposer)
                )
            },
            {
                typeof(CompleteDiffieHandshakeMessageComposer),
                new CompleteDiffieHandshakeMessageSerializer(
                    ids.Outgoing(MessageComposer.CompleteDiffieHandshakeMessageComposer)
                )
            },
            {
                typeof(GenericErrorMessage),
                new GenericErrorMessageSerializer(
                    ids.Outgoing(MessageComposer.GenericErrorMessageComposer)
                )
            },
            {
                typeof(InitDiffieHandshakeMessageComposer),
                new InitDiffieHandshakeMessageSerializer(
                    ids.Outgoing(MessageComposer.InitDiffieHandshakeMessageComposer)
                )
            },
            {
                typeof(IsFirstLoginOfDayMessage),
                new IsFirstLoginOfDayMessageSerializer(
                    ids.Outgoing(MessageComposer.IsFirstLoginOfDayMessageComposer)
                )
            },
            {
                typeof(NoobnessLevelMessage),
                new NoobnessLevelMessageSerializer(
                    ids.Outgoing(MessageComposer.NoobnessLevelMessageComposer)
                )
            },
            {
                typeof(PingMessage),
                new PingMessageSerializer(ids.Outgoing(MessageComposer.PingMessageComposer))
            },
            {
                typeof(UniqueMachineIdMessage),
                new UniqueMachineIdMessageSerializer(
                    ids.Outgoing(MessageComposer.UniqueMachineIDMessageComposer)
                )
            },
            {
                typeof(UserObjectMessage),
                new UserObjectMessageSerializer(
                    ids.Outgoing(MessageComposer.UserObjectMessageComposer)
                )
            },
            {
                typeof(UserRightsMessage),
                new UserRightsMessageSerializer(
                    ids.Outgoing(MessageComposer.UserRightsMessageComposer)
                )
            },
            #endregion

            #region Mysterybox
            {
                typeof(CancelMysteryBoxWaitMessageComposer),
                new CancelMysteryBoxWaitMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CancelMysteryBoxWaitMessageComposer)
                )
            },
            {
                typeof(GotMysteryBoxPrizeMessageComposer),
                new GotMysteryBoxPrizeMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GotMysteryBoxPrizeMessageComposer)
                )
            },
            {
                typeof(MysteryBoxKeysMessageComposer),
                new MysteryBoxKeysMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.MysteryBoxKeysMessageComposer)
                )
            },
            {
                typeof(ShowMysteryBoxWaitMessageComposer),
                new ShowMysteryBoxWaitMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ShowMysteryBoxWaitMessageComposer)
                )
            },
            #endregion

            #region Navigator
            {
                typeof(CanCreateRoomEventMessageComposer),
                new CanCreateRoomEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CanCreateRoomEventMessageComposer)
                )
            },
            {
                typeof(CanCreateRoomMessageComposer),
                new CanCreateRoomMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CanCreateRoomMessageComposer)
                )
            },
            {
                typeof(CategoriesWithVisitorCountMessageComposer),
                new CategoriesWithVisitorCountMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CategoriesWithVisitorCountMessageComposer)
                )
            },
            {
                typeof(CompetitionRoomsDataMessageComposer),
                new CompetitionRoomsDataMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CompetitionRoomsDataMessageComposer)
                )
            },
            {
                typeof(ConvertedRoomIdMessageComposer),
                new ConvertedRoomIdMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ConvertedRoomIdMessageComposer)
                )
            },
            {
                typeof(DoorbellMessageComposer),
                new DoorbellMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.DoorbellMessageComposer)
                )
            },
            {
                typeof(FavouriteChangedMessageComposer),
                new FavouriteChangedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.FavouriteChangedMessageComposer)
                )
            },
            {
                typeof(FavouritesMessageComposer),
                new FavouritesMessageSerializer(
                    ids.Outgoing(MessageComposer.FavouritesMessageComposer)
                )
            },
            {
                typeof(FlatAccessDeniedMessageComposer),
                new FlatAccessDeniedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.FlatAccessDeniedMessageComposer)
                )
            },
            {
                typeof(FlatCreatedMessageComposer),
                new FlatCreatedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.FlatCreatedMessageComposer)
                )
            },
            {
                typeof(GetGuestRoomResultMessageComposer),
                new GetGuestRoomResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GetGuestRoomResultMessageComposer)
                )
            },
            {
                typeof(GuestRoomSearchResultMessageComposer),
                new GuestRoomSearchResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GuestRoomSearchResultMessageComposer)
                )
            },
            {
                typeof(NavigatorSettingsMessageComposer),
                new NavigatorSettingsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.NavigatorSettingsMessageComposer)
                )
            },
            {
                typeof(OfficialRoomsMessageComposer),
                new OfficialRoomsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.OfficialRoomsMessageComposer)
                )
            },
            {
                typeof(PopularRoomTagsResultMessageComposer),
                new PopularRoomTagsResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PopularRoomTagsResultMessageComposer)
                )
            },
            {
                typeof(RoomEventCancelMessageComposer),
                new RoomEventCancelMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RoomEventCancelMessageComposer)
                )
            },
            {
                typeof(RoomEventMessageComposer),
                new RoomEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RoomEventMessageComposer)
                )
            },
            {
                typeof(RoomInfoUpdatedMessageComposer),
                new RoomInfoUpdatedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RoomInfoUpdatedMessageComposer)
                )
            },
            {
                typeof(RoomRatingMessageComposer),
                new RoomRatingMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RoomRatingMessageComposer)
                )
            },
            {
                typeof(UserEventCatsMessageComposer),
                new UserEventCatsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UserEventCatsMessageComposer)
                )
            },
            {
                typeof(UserFlatCatsMessageComposer),
                new UserFlatCatsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UserFlatCatsMessageComposer)
                )
            },
            #endregion

            #region NewNavigator
            {
                typeof(NavigatorCollapsedCategoriesMessage),
                new NavigatorCollapsedCategoriesMessageSerializer(
                    ids.Outgoing(MessageComposer.NavigatorCollapsedCategoriesMessageComposer)
                )
            },
            {
                typeof(NavigatorLiftedRoomsMessage),
                new NavigatorLiftedRoomsMessageSerializer(
                    ids.Outgoing(MessageComposer.NavigatorLiftedRoomsMessageComposer)
                )
            },
            {
                typeof(NavigatorMetaDataMessage),
                new NavigatorMetaDataMessageSerializer(
                    ids.Outgoing(MessageComposer.NavigatorMetaDataMessageComposer)
                )
            },
            {
                typeof(NavigatorSavedSearchesMessage),
                new NavigatorSavedSearchesMessageSerializer(
                    ids.Outgoing(MessageComposer.NavigatorSavedSearchesMessageComposer)
                )
            },
            {
                typeof(NavigatorSearchResultBlocksMessageComposer),
                new NavigatorSearchResultBlocksMessageSerializer(
                    ids.Outgoing(MessageComposer.NavigatorSearchResultBlocksMessageComposer)
                )
            },
            {
                typeof(NewNavigatorPreferencesMessageComposer),
                new NewNavigatorPreferencesMessageSerializer(
                    ids.Outgoing(MessageComposer.NewNavigatorPreferencesMessageComposer)
                )
            },
            #endregion

            #region Notifications
            {
                typeof(ActivityPointsMessageComposer),
                new ActivityPointsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ActivityPointsMessageComposer)
                )
            },
            {
                typeof(ClubGiftNotificationEventMessageComposer),
                new ClubGiftNotificationEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ClubGiftNotificationMessageComposer)
                )
            },
            {
                typeof(ElementPointerMessageComposer),
                new ElementPointerMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ElementPointerMessageComposer)
                )
            },
            {
                typeof(HabboAchievementNotificationMessageComposer),
                new HabboAchievementNotificationMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.HabboAchievementNotificationMessageComposer)
                )
            },
            {
                typeof(HabboActivityPointNotificationMessageComposer),
                new HabboActivityPointNotificationMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.HabboActivityPointNotificationMessageComposer)
                )
            },
            {
                typeof(HabboBroadcastMessageComposer),
                new HabboBroadcastMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.HabboBroadcastMessageComposer)
                )
            },
            {
                typeof(InfoFeedEnableMessageComposer),
                new InfoFeedEnableMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.InfoFeedEnableMessageComposer)
                )
            },
            {
                typeof(MOTDNotificationEventMessageComposer),
                new MOTDNotificationEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.MOTDNotificationMessageComposer)
                )
            },
            {
                typeof(NotificationDialogMessageComposer),
                new NotificationDialogMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.NotificationDialogMessageComposer)
                )
            },
            {
                typeof(OfferRewardDeliveredMessageComposer),
                new OfferRewardDeliveredMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.OfferRewardDeliveredMessageComposer)
                )
            },
            {
                typeof(PetLevelNotificationEventMessageComposer),
                new PetLevelNotificationEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PetLevelNotificationMessageComposer)
                )
            },
            {
                typeof(RestoreClientMessageComposer),
                new RestoreClientMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RestoreClientMessageComposer)
                )
            },
            #endregion

            #region Perk
            {
                typeof(PerkAllowancesMessageComposer),
                new PerkAllowancesMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PerkAllowancesMessageComposer)
                )
            },
            #endregion

            #region Preferences
            {
                typeof(DiscordPreferencesMessageComposer),
                new DiscordPreferencesMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.DiscordPreferencesMessageComposer)
                )
            },
            {
                typeof(AccountPreferencesEventMessageComposer),
                new AccountPreferencesEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.AccountPreferencesMessageComposer)
                )
            },
            {
                typeof(GetCustomFilterResultMessageComposer),
                new GetCustomFilterResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GetCustomFilterResultMessageComposer)
                )
            },
            {
                typeof(ModifyCustomFilterResultMessageComposer),
                new ModifyCustomFilterResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ModifyCustomFilterResultMessageComposer)
                )
            },
            #endregion

            #region Recycler
            {
                typeof(RecyclerFinishedMessageComposer),
                new RecyclerFinishedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RecyclerFinishedMessageComposer)
                )
            },
            {
                typeof(RecyclerPrizesMessageComposer),
                new RecyclerPrizesMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RecyclerPrizesMessageComposer)
                )
            },
            {
                typeof(RecyclerStatusMessageComposer),
                new RecyclerStatusMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RecyclerStatusMessageComposer)
                )
            },
            #endregion

            #region Room

            #region Room Action
            {
                typeof(AvatarEffectMessageComposer),
                new AvatarEffectMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.AvatarEffectMessageComposer)
                )
            },
            {
                typeof(CarryObjectMessageComposer),
                new CarryObjectMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CarryObjectMessageComposer)
                )
            },
            {
                typeof(DanceMessageComposer),
                new DanceMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.DanceMessageComposer)
                )
            },
            {
                typeof(ExpressionMessageComposer),
                new ExpressionMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ExpressionMessageComposer)
                )
            },
            {
                typeof(SleepMessageComposer),
                new SleepMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.SleepMessageComposer)
                )
            },
            {
                typeof(UseObjectMessageComposer),
                new UseObjectMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UseObjectMessageComposer)
                )
            },
            #endregion

            #region Room Bots
            {
                typeof(BotCommandConfigurationMessageComposer),
                new BotCommandConfigurationMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.BotCommandConfigurationMessageComposer)
                )
            },
            {
                typeof(BotErrorMessageComposer),
                new BotErrorMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.BotErrorMessageComposer)
                )
            },
            {
                typeof(BotForceOpenContextMenuMessageComposer),
                new BotForceOpenContextMenuMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.BotForceOpenContextMenuMessageComposer)
                )
            },
            {
                typeof(BotSkillListUpdateMessageComposer),
                new BotSkillListUpdateMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.BotSkillListUpdateMessageComposer)
                )
            },
            #endregion

            #region Room Chat
            {
                typeof(ChatMessageComposer),
                new ChatMessageComposerSerializer(ids.Outgoing(MessageComposer.ChatMessageComposer))
            },
            {
                typeof(FloodControlMessageComposer),
                new FloodControlMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.FloodControlMessageComposer)
                )
            },
            {
                typeof(RemainingMutePeriodMessageComposer),
                new RemainingMutePeriodMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RemainingMutePeriodMessageComposer)
                )
            },
            {
                typeof(RoomChatSettingsMessageComposer),
                new RoomChatSettingsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RoomChatSettingsMessageComposer)
                )
            },
            {
                typeof(RoomFilterSettingsMessageComposer),
                new RoomFilterSettingsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RoomFilterSettingsMessageComposer)
                )
            },
            {
                typeof(ShoutMessageComposer),
                new ShoutMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ShoutMessageComposer)
                )
            },
            {
                typeof(SpecialSystemChatMessageComposer),
                new SpecialSystemChatMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.SpecialSystemChatMessageComposer)
                )
            },
            {
                typeof(UserTypingMessageComposer),
                new UserTypingMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UserTypingMessageComposer)
                )
            },
            {
                typeof(WhisperMessageComposer),
                new WhisperMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WhisperMessageComposer)
                )
            },
            #endregion

            #region Room Engine
            {
                typeof(BuildersClubPlacementWarningMessageComposer),
                new BuildersClubPlacementWarningMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.BuildersClubPlacementWarningMessageComposer)
                )
            },
            {
                typeof(FavoriteMembershipUpdateMessageComposer),
                new FavoriteMembershipUpdateMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.FavoriteMembershipUpdateMessageComposer)
                )
            },
            {
                typeof(FloorHeightMapMessageComposer),
                new FloorHeightMapMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.FloorHeightMapMessageComposer)
                )
            },
            {
                typeof(FurnitureAliasesMessageComposer),
                new FurnitureAliasesMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.FurnitureAliasesMessageComposer)
                )
            },
            {
                typeof(HeightMapMessageComposer),
                new HeightMapMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.HeightMapMessageComposer)
                )
            },
            {
                typeof(HeightMapUpdateMessageComposer),
                new HeightMapUpdateMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.HeightMapUpdateMessageComposer)
                )
            },
            {
                typeof(ItemAddMessageComposer),
                new ItemAddMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ItemAddMessageComposer)
                )
            },
            {
                typeof(ItemDataUpdateMessageComposer),
                new ItemDataUpdateMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ItemDataUpdateMessageComposer)
                )
            },
            {
                typeof(ItemRemoveMessageComposer),
                new ItemRemoveMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ItemRemoveMessageComposer)
                )
            },
            {
                typeof(ItemRemoveMultipleMessageComposer),
                new ItemRemoveMultipleMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ItemRemoveMultipleMessageComposer)
                )
            },
            {
                typeof(ItemsMessageComposer),
                new ItemsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ItemsMessageComposer)
                )
            },
            {
                typeof(ItemsStateUpdateMessageComposer),
                new ItemsStateUpdateMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ItemsStateUpdateMessageComposer)
                )
            },
            {
                typeof(ItemStateUpdateMessageComposer),
                new ItemStateUpdateMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ItemStateUpdateMessageComposer)
                )
            },
            {
                typeof(ItemUpdateMessageComposer),
                new ItemUpdateMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ItemUpdateMessageComposer)
                )
            },
            {
                typeof(ObjectAddMessageComposer),
                new ObjectAddMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ObjectAddMessageComposer)
                )
            },
            {
                typeof(ObjectDataUpdateMessageComposer),
                new ObjectDataUpdateMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ObjectDataUpdateMessageComposer)
                )
            },
            {
                typeof(FurniRecolorUpdateMessageComposer),
                new FurniRecolorUpdateMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.FurniRecolorUpdateMessageComposer)
                )
            },
            {
                typeof(ObjectRemoveConfirmMessageComposer),
                new ObjectRemoveConfirmMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ObjectRemoveConfirmMessageComposer)
                )
            },
            {
                typeof(ObjectRemoveMessageComposer),
                new ObjectRemoveMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ObjectRemoveMessageComposer)
                )
            },
            {
                typeof(ObjectRemoveMultipleMessageComposer),
                new ObjectRemoveMultipleMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ObjectRemoveMultipleMessageComposer)
                )
            },
            {
                typeof(ObjectsDataUpdateMessageComposer),
                new ObjectsDataUpdateMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ObjectsDataUpdateMessageComposer)
                )
            },
            {
                typeof(ObjectsMessageComposer),
                new ObjectsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ObjectsMessageComposer)
                )
            },
            {
                typeof(ObjectUpdateMessageComposer),
                new ObjectUpdateMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ObjectUpdateMessageComposer)
                )
            },
            {
                typeof(RoomEntryInfoMessageComposer),
                new RoomEntryInfoMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RoomEntryInfoMessageComposer)
                )
            },
            {
                typeof(RoomPropertyMessageComposer),
                new RoomPropertyMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RoomPropertyMessageComposer)
                )
            },
            {
                typeof(RoomVisualizationSettingsMessageComposer),
                new RoomVisualizationSettingsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RoomVisualizationSettingsMessageComposer)
                )
            },
            {
                typeof(SlideObjectBundleMessageComposer),
                new SlideObjectBundleMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.SlideObjectBundleMessageComposer)
                )
            },
            {
                typeof(SpecialRoomEffectMessageComposer),
                new SpecialRoomEffectMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.SpecialRoomEffectMessageComposer)
                )
            },
            {
                typeof(UserChangeMessageComposer),
                new UserChangeMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UserChangeMessageComposer)
                )
            },
            {
                typeof(UserRemoveMessageComposer),
                new UserRemoveMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UserRemoveMessageComposer)
                )
            },
            {
                typeof(UsersMessageComposer),
                new UsersMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UsersMessageComposer)
                )
            },
            {
                typeof(UserUpdateMessageComposer),
                new UserUpdateMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UserUpdateMessageComposer)
                )
            },
            {
                typeof(WiredMovementsMessageComposer),
                new WiredMovementsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredMovementsMessageComposer)
                )
            },
            #endregion

            #region Room Furniture
            {
                typeof(AreaHideMessageComposer),
                new AreaHideMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.AreaHideMessageComposer)
                )
            },
            {
                typeof(CustomUserNotificationMessageComposer),
                new CustomUserNotificationMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CustomUserNotificationMessageComposer)
                )
            },
            {
                typeof(DiceValueMessageComposer),
                new DiceValueMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.DiceValueMessageComposer)
                )
            },
            {
                typeof(FurniRentOrBuyoutOfferMessageComposer),
                new FurniRentOrBuyoutOfferMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.FurniRentOrBuyoutOfferMessageComposer)
                )
            },
            {
                typeof(GuildFurniContextMenuInfoMessageComposer),
                new GuildFurniContextMenuInfoMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GuildFurniContextMenuInfoMessageComposer)
                )
            },
            {
                typeof(OneWayDoorStatusMessageComposer),
                new OneWayDoorStatusMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.OneWayDoorStatusMessageComposer)
                )
            },
            {
                typeof(OpenPetPackageRequestedMessageComposer),
                new OpenPetPackageRequestedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.OpenPetPackageRequestedMessageComposer)
                )
            },
            {
                typeof(OpenPetPackageResultMessageComposer),
                new OpenPetPackageResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.OpenPetPackageResultMessageComposer)
                )
            },
            {
                typeof(PresentOpenedMessageComposer),
                new PresentOpenedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PresentOpenedMessageComposer)
                )
            },
            {
                typeof(RentableSpaceRentFailedMessageComposer),
                new RentableSpaceRentFailedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RentableSpaceRentFailedMessageComposer)
                )
            },
            {
                typeof(RentableSpaceRentOkMessageComposer),
                new RentableSpaceRentOkMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RentableSpaceRentOkMessageComposer)
                )
            },
            {
                typeof(RentableSpaceStatusMessageComposer),
                new RentableSpaceStatusMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RentableSpaceStatusMessageComposer)
                )
            },
            {
                typeof(RequestSpamWallPostItMessageComposer),
                new RequestSpamWallPostItMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RequestSpamWallPostItMessageComposer)
                )
            },
            {
                typeof(RoomDimmerPresetsMessageComposer),
                new RoomDimmerPresetsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RoomDimmerPresetsMessageComposer)
                )
            },
            {
                typeof(RoomMessageNotificationMessageComposer),
                new RoomMessageNotificationMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RoomMessageNotificationMessageComposer)
                )
            },
            {
                typeof(TeleportRelinkResultMessageComposer),
                new TeleportRelinkResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.TeleportRelinkResultMessageComposer)
                )
            },
            {
                typeof(YoutubeControlVideoMessageComposer),
                new YoutubeControlVideoMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.YoutubeControlVideoMessageComposer)
                )
            },
            {
                typeof(YoutubeDisplayPlaylistsMessageComposer),
                new YoutubeDisplayPlaylistsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.YoutubeDisplayPlaylistsMessageComposer)
                )
            },
            {
                typeof(YoutubeDisplayVideoMessageComposer),
                new YoutubeDisplayVideoMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.YoutubeDisplayVideoMessageComposer)
                )
            },
            #endregion

            #region Room Layout
            {
                typeof(RoomEntryTileMessageComposer),
                new RoomEntryTileMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RoomEntryTileMessageComposer)
                )
            },
            {
                typeof(RoomOccupiedTilesMessageComposer),
                new RoomOccupiedTilesMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RoomOccupiedTilesMessageComposer)
                )
            },
            #endregion

            #region Room Permissions
            {
                typeof(YouAreControllerMessageComposer),
                new YouAreControllerMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.YouAreControllerMessageComposer)
                )
            },
            {
                typeof(YouAreNotControllerMessageComposer),
                new YouAreNotControllerMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.YouAreNotControllerMessageComposer)
                )
            },
            {
                typeof(YouAreOwnerMessageComposer),
                new YouAreOwnerMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.YouAreOwnerMessageComposer)
                )
            },
            #endregion

            #region Room Pets
            {
                typeof(PetBreedingResultEventMessageComposer),
                new PetBreedingResultEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PetBreedingResultMessageComposer)
                )
            },
            {
                typeof(PetCommandsMessageComposer),
                new PetCommandsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PetCommandsMessageComposer)
                )
            },
            {
                typeof(PetExperienceMessageComposer),
                new PetExperienceMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PetExperienceMessageComposer)
                )
            },
            {
                typeof(PetFigureUpdateMessageComposer),
                new PetFigureUpdateMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PetFigureUpdateMessageComposer)
                )
            },
            {
                typeof(PetInfoMessageComposer),
                new PetInfoMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PetInfoMessageComposer)
                )
            },
            {
                typeof(PetLevelUpdateMessageComposer),
                new PetLevelUpdateMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PetLevelUpdateMessageComposer)
                )
            },
            {
                typeof(PetPlacingErrorMessageComposer),
                new PetPlacingErrorMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PetPlacingErrorMessageComposer)
                )
            },
            {
                typeof(PetRespectFailedMessageComposer),
                new PetRespectFailedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PetRespectFailedMessageComposer)
                )
            },
            {
                typeof(PetStatusUpdateMessageComposer),
                new PetStatusUpdateMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PetStatusUpdateMessageComposer)
                )
            },
            #endregion

            #region Room Session
            {
                typeof(CantConnectMessageComposer),
                new CantConnectMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CantConnectMessageComposer)
                )
            },
            {
                typeof(ConfigurationItemStatesMessageComposer),
                new ConfigurationItemStatesMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ConfigurationItemStatesMessageComposer)
                )
            },
            {
                typeof(CloseConnectionMessageComposer),
                new CloseConnectionMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CloseConnectionMessageComposer)
                )
            },
            {
                typeof(FlatAccessibleMessageComposer),
                new FlatAccessibleMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.FlatAccessibleMessageComposer)
                )
            },
            {
                typeof(GamePlayerValueMessageComposer),
                new GamePlayerValueMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GamePlayerValueMessageComposer)
                )
            },
            /* {
                typeof(HanditemConfigurationMessageComposer),
                new HanditemConfigurationMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.HanditemConfigurationMessageComposer)
                )
            }, */
            {
                typeof(OpenConnectionMessageComposer),
                new OpenConnectionMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.OpenConnectionMessageComposer)
                )
            },
            {
                typeof(RoomForwardMessageComposer),
                new RoomForwardMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RoomForwardMessageComposer)
                )
            },
            {
                typeof(RoomQueueStatusMessageComposer),
                new RoomQueueStatusMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RoomQueueStatusMessageComposer)
                )
            },
            {
                typeof(RoomReadyMessageComposer),
                new RoomReadyMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RoomReadyMessageComposer)
                )
            },
            {
                typeof(YouAreNotSpectatorMessageComposer),
                new YouAreNotSpectatorMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.YouAreNotSpectatorMessageComposer)
                )
            },
            {
                typeof(YouArePlayingGameMessageComposer),
                new YouArePlayingGameMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.YouArePlayingGameMessageComposer)
                )
            },
            {
                typeof(YouAreSpectatorMessageComposer),
                new YouAreSpectatorMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.YouAreSpectatorMessageComposer)
                )
            },
            #endregion

            #endregion

            #region Tracking
            {
                typeof(LatencyPingResponseMessage),
                new LatencyPingResponseMessageSerializer(
                    ids.Outgoing(MessageComposer.LatencyPingResponseMessageComposer)
                )
            },
            #endregion

            #region Userdefinedroomevents
            {
                typeof(OpenEventMessageComposer),
                new OpenEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.OpenMessageComposer)
                )
            },
            {
                typeof(WiredFurniActionEventMessageComposer),
                new WiredFurniActionEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredFurniActionMessageComposer)
                )
            },
            {
                typeof(WiredFurniAddonEventMessageComposer),
                new WiredFurniAddonEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredFurniAddonMessageComposer)
                )
            },
            {
                typeof(WiredFurniConditionEventMessageComposer),
                new WiredFurniConditionEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredFurniConditionMessageComposer)
                )
            },
            {
                typeof(WiredFurniSelectorEventMessageComposer),
                new WiredFurniSelectorEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredFurniSelectorMessageComposer)
                )
            },
            {
                typeof(WiredFurniTriggerEventMessageComposer),
                new WiredFurniTriggerEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredFurniTriggerMessageComposer)
                )
            },
            {
                typeof(WiredFurniVariableEventMessageComposer),
                new WiredFurniVariableEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredFurniVariableMessageComposer)
                )
            },
            {
                typeof(VariableFxConfigsMessageComposer),
                new VariableFxConfigsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.VariableFxConfigsMessageComposer)
                )
            },
            {
                typeof(VariableFxConfigsRemovedMessageComposer),
                new VariableFxConfigsRemovedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.VariableFxConfigsRemovedMessageComposer)
                )
            },
            {
                typeof(VariableLeaderboardSnapshotMessageComposer),
                new VariableLeaderboardSnapshotMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.VariableLeaderboardSnapshotMessageComposer)
                )
            },
            {
                typeof(VariableLeaderboardChunkUpdateMessageComposer),
                new VariableLeaderboardChunkUpdateMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.VariableLeaderboardChunkUpdateMessageComposer)
                )
            },
            {
                typeof(VariableFxStatusMessageComposer),
                new VariableFxStatusMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.VariableFxStatusMessageComposer)
                )
            },
            {
                typeof(VariableFxStatusRemovedMessageComposer),
                new VariableFxStatusRemovedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.VariableFxStatusRemovedMessageComposer)
                )
            },
            {
                typeof(WiredFurniTransparencyMessageComposer),
                new WiredFurniTransparencyMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredFurniTransparencyMessageComposer)
                )
            },
            {
                typeof(WiredUserTransparencyMessageComposer),
                new WiredUserTransparencyMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredUserTransparencyMessageComposer)
                )
            },
            {
                typeof(WiredClickSettingsMessageComposer),
                new WiredClickSettingsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredClickSettingsMessageComposer)
                )
            },
            {
                typeof(WiredFurniHighlightMessageComposer),
                new WiredFurniHighlightMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredFurniHighlightMessageComposer)
                )
            },
            {
                typeof(WiredUserHighlightMessageComposer),
                new WiredUserHighlightMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredUserHighlightMessageComposer)
                )
            },
            {
                typeof(WiredFurniVisualizationStateMessageComposer),
                new WiredFurniVisualizationStateMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredFurniVisualizationStateMessageComposer)
                )
            },
            {
                typeof(WiredUserVisualizationStateMessageComposer),
                new WiredUserVisualizationStateMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredUserVisualizationStateMessageComposer)
                )
            },
            {
                typeof(WiredClickUserResponseMessageComposer),
                new WiredClickUserResponseMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredClickUserResponseMessageComposer)
                )
            },
            {
                typeof(WiredWebApiKeyResultMessageComposer),
                new WiredWebApiKeyResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredWebApiKeyResultMessageComposer)
                )
            },
            {
                typeof(WiredUiEditorOpenMessageComposer),
                new WiredUiEditorOpenMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredUiEditorOpenMessageComposer)
                )
            },
            {
                typeof(WiredUiEditorMessageComposer),
                new WiredUiEditorMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredUiEditorMessageComposer)
                )
            },
            {
                typeof(WiredUiSaveResultMessageComposer),
                new WiredUiSaveResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredUiSaveResultMessageComposer)
                )
            },
            {
                typeof(WiredUiShowMessageComposer),
                new WiredUiShowMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredUiShowMessageComposer)
                )
            },
            {
                typeof(WiredUiHideMessageComposer),
                new WiredUiHideMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredUiHideMessageComposer)
                )
            },
            {
                typeof(WiredUiInputResultMessageComposer),
                new WiredUiInputResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredUiInputResultMessageComposer)
                )
            },
            {
                typeof(WiredCinematicMessageComposer),
                new WiredCinematicMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredCinematicMessageComposer)
                )
            },
            {
                typeof(WiredPlaySampleMessageComposer),
                new WiredPlaySampleMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredPlaySampleMessageComposer)
                )
            },
            {
                typeof(WiredFurniContextMenuMessageComposer),
                new WiredFurniContextMenuMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredFurniContextMenuMessageComposer)
                )
            },
            {
                typeof(FurnitureLabelsAndRegionsMessageComposer),
                new FurnitureLabelsAndRegionsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.FurnitureLabelsAndRegionsMessageComposer)
                )
            },
            {
                typeof(FurnitureLabelsAndRegionsUpdateMessageComposer),
                new FurnitureLabelsAndRegionsUpdateMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.FurnitureLabelsAndRegionsUpdateMessageComposer)
                )
            },
            {
                typeof(WiredEnvironmentMessageComposer),
                new WiredEnvironmentMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredEnvironmentMessageComposer)
                )
            },
            {
                typeof(WiredRewardResultMessageComposer),
                new WiredRewardResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredRewardResultMessageComposer)
                )
            },
            {
                typeof(WiredSaveSuccessEventMessageComposer),
                new WiredSaveSuccessEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredSaveSuccessMessageComposer)
                )
            },
            {
                typeof(WiredValidationErrorEventMessageComposer),
                new WiredValidationErrorEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredValidationErrorMessageComposer)
                )
            },
            {
                typeof(WiredAllVariableHoldersEventMessageComposer),
                new WiredAllVariableHoldersEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredAllVariableHoldersMessageComposer)
                )
            },
            {
                typeof(WiredAllVariablesDiffsEventMessageComposer),
                new WiredAllVariablesDiffsEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredAllVariablesDiffsMessageComposer)
                )
            },
            {
                typeof(WiredAllVariablesHashEventMessageComposer),
                new WiredAllVariablesHashEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredAllVariablesHashMessageComposer)
                )
            },
            {
                typeof(WiredErrorLogsEventMessageComposer),
                new WiredErrorLogsEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredErrorLogsMessageComposer)
                )
            },
            {
                typeof(WiredRoomLogsMessageComposer),
                new WiredRoomLogsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredRoomLogsMessageComposer)
                )
            },
            {
                typeof(WiredMenuErrorEventMessageComposer),
                new WiredMenuErrorEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredMenuErrorMessageComposer)
                )
            },
            {
                typeof(WiredPermissionsEventMessageComposer),
                new WiredPermissionsEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredPermissionsMessageComposer)
                )
            },
            {
                typeof(WiredRoomSettingsEventMessageComposer),
                new WiredRoomSettingsEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredRoomSettingsMessageComposer)
                )
            },
            {
                typeof(WiredRoomStatsEventMessageComposer),
                new WiredRoomStatsEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredRoomStatsMessageComposer)
                )
            },
            {
                typeof(WiredVariablesForObjectEventMessageComposer),
                new WiredVariablesForObjectEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredVariablesForObjectMessageComposer)
                )
            },
            {
                typeof(WiredUserVariablesListMessageComposer),
                new WiredUserVariablesListMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredUserVariablesListMessageComposer)
                )
            },
            {
                typeof(WiredUserPermanentVariablesMessageComposer),
                new WiredUserPermanentVariablesMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredUserPermanentVariablesMessageComposer)
                )
            },
            {
                typeof(WiredSetUserPermanentVariableResultMessageComposer),
                new WiredSetUserPermanentVariableResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredSetUserPermanentVariableResultMessageComposer)
                )
            },
            #region Userdefinedroomevents Wiredtrading
            {
                typeof(WiredContractContentsMessageComposer),
                new WiredContractContentsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredContractContentsMessageComposer)
                )
            },
            {
                typeof(WiredContractUpdateResultMessageComposer),
                new WiredContractUpdateResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredContractUpdateResultMessageComposer)
                )
            },
            {
                typeof(WiredLinkConfigurationInvalidatedMessageComposer),
                new WiredLinkConfigurationInvalidatedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredLinkConfigurationInvalidatedMessageComposer)
                )
            },
            {
                typeof(WiredLinkConfigurationMessageComposer),
                new WiredLinkConfigurationMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredLinkConfigurationMessageComposer)
                )
            },
            {
                typeof(WiredLinkConnectionsMessageComposer),
                new WiredLinkConnectionsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredLinkConnectionsMessageComposer)
                )
            },
            {
                typeof(WiredLinkOpenMessageComposer),
                new WiredLinkOpenMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredLinkOpenMessageComposer)
                )
            },
            {
                typeof(WiredLinkOperationResultMessageComposer),
                new WiredLinkOperationResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredLinkOperationResultMessageComposer)
                )
            },
            {
                typeof(WiredOpenContractMessageComposer),
                new WiredOpenContractMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredOpenContractMessageComposer)
                )
            },
            {
                typeof(SelfDonationResultMessageComposer),
                new SelfDonationResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.SelfDonationResultMessageComposer)
                )
            },
            {
                typeof(WiredTradeCancelledMessageComposer),
                new WiredTradeCancelledMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredTradeCancelledMessageComposer)
                )
            },
            {
                typeof(WiredTradeCompletedMessageComposer),
                new WiredTradeCompletedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredTradeCompletedMessageComposer)
                )
            },
            {
                typeof(WiredTradeInitiateMessageComposer),
                new WiredTradeInitiateMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredTradeInitiateMessageComposer)
                )
            },
            {
                typeof(WiredTradeItemsUpdateMessageComposer),
                new WiredTradeItemsUpdateMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredTradeItemsUpdateMessageComposer)
                )
            },
            {
                typeof(WiredTradeTransactionNotificationMessageComposer),
                new WiredTradeTransactionNotificationMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredTradeTransactionNotificationMessageComposer)
                )
            },
            {
                typeof(WiredTransactionFailMessageComposer),
                new WiredTransactionFailMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredTransactionFailMessageComposer)
                )
            },
            {
                typeof(WiredTransactionLogDetailsMessageComposer),
                new WiredTransactionLogDetailsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredTransactionLogDetailsMessageComposer)
                )
            },
            {
                typeof(WiredTransactionLogListMessageComposer),
                new WiredTransactionLogListMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredTransactionLogListMessageComposer)
                )
            },
            {
                typeof(WiredTransactionSuccessMessageComposer),
                new WiredTransactionSuccessMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WiredTransactionSuccessMessageComposer)
                )
            },
            #endregion
            #endregion

            #region Users
            {
                typeof(AccountSafetyLockStatusChangeMessageComposer),
                new AccountSafetyLockStatusChangeMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.AccountSafetyLockStatusChangeMessageComposer)
                )
            },
            {
                typeof(ApproveNameMessageComposer),
                new ApproveNameMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ApproveNameMessageComposer)
                )
            },
            {
                typeof(ChangeEmailResultEventMessageComposer),
                new ChangeEmailResultEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ChangeEmailResultMessageComposer)
                )
            },
            {
                typeof(EmailStatusResultEventMessageComposer),
                new EmailStatusResultEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.EmailStatusResultMessageComposer)
                )
            },
            {
                typeof(ExtendedProfileMessageComposer),
                new ExtendedProfileMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ExtendedProfileMessageComposer)
                )
            },
            {
                typeof(ExtendedProfileChangedMessageComposer),
                new ExtendedProfileChangedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ExtendedProfileChangedMessageComposer)
                )
            },
            {
                typeof(IgnoredUsersMessageComposer),
                new IgnoredUsersMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.IgnoredUsersMessageComposer)
                )
            },
            {
                typeof(IgnoreResultMessageComposer),
                new IgnoreResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.IgnoreResultMessageComposer)
                )
            },
            {
                typeof(BlockListMessageComposer),
                new BlockListMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.BlockListMessageComposer)
                )
            },
            {
                typeof(BlockUserUpdateMessageComposer),
                new BlockUserUpdateMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.BlockUserUpdateMessageComposer)
                )
            },
            {
                typeof(RelationshipStatusInfoEventMessageComposer),
                new RelationshipStatusInfoEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RelationshipStatusInfoMessageComposer)
                )
            },
            {
                typeof(ScrSendUserInfoMessageComposer),
                new ScrSendUserInfoMessageSerializer(
                    ids.Outgoing(MessageComposer.ScrSendUserInfoMessageComposer)
                )
            },
            #endregion

            #region Room Settings
            {
                typeof(MuteAllInRoomEventMessageComposer),
                new MuteAllInRoomEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.MuteAllInRoomMessageComposer)
                )
            },
            #endregion

            #region Valut
            {
                typeof(CreditVaultStatusMessageComposer),
                new CreditVaultStatusMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CreditVaultStatusMessageComposer)
                )
            },
            {
                typeof(IncomeRewardClaimResponseMessageComposer),
                new IncomeRewardClaimResponseMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.IncomeRewardClaimResponseMessageComposer)
                )
            },
            {
                typeof(IncomeRewardStatusMessageComposer),
                new IncomeRewardStatusMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.IncomeRewardStatusMessageComposer)
                )
            },
            {
                typeof(IncomeRewardNotificationMessageComposer),
                new IncomeRewardNotificationMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.IncomeRewardNotificationMessageComposer)
                )
            },
            {
                typeof(ChestPreferencesUpdateSuccessMessageComposer),
                new ChestPreferencesUpdateSuccessMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ChestPreferencesUpdateSuccessMessageComposer)
                )
            },
            {
                typeof(CoinsChestContentsMessageComposer),
                new CoinsChestContentsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CoinsChestContentsMessageComposer)
                )
            },
            {
                typeof(ItemsChestContentsChunkMessageComposer),
                new ItemsChestContentsChunkMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ItemsChestContentsChunkMessageComposer)
                )
            },
            {
                typeof(ItemsChestContentsUpdatedMessageComposer),
                new ItemsChestContentsUpdatedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ItemsChestContentsUpdatedMessageComposer)
                )
            },
            {
                typeof(OpenChestMessageComposer),
                new OpenChestMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.OpenChestMessageComposer)
                )
            },
            {
                typeof(UpgradeChestResultMessageComposer),
                new UpgradeChestResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UpgradeChestResultMessageComposer)
                )
            },
            #endregion
            #region Campaign
            {
                typeof(CampaignCalendarDoorOpenedMessageComposer),
                new CampaignCalendarDoorOpenedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CampaignCalendarDoorOpenedMessageComposer)
                )
            },
            #endregion

            #region Competition
            {
                typeof(CompetitionEntrySubmitResultMessageComposer),
                new CompetitionEntrySubmitResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CompetitionEntrySubmitResultMessageComposer)
                )
            },
            {
                typeof(CompetitionVotingInfoMessageComposer),
                new CompetitionVotingInfoMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CompetitionVotingInfoMessageComposer)
                )
            },
            {
                typeof(CurrentTimingCodeMessageComposer),
                new CurrentTimingCodeMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CurrentTimingCodeMessageComposer)
                )
            },
            {
                typeof(IsUserPartOfCompetitionMessageComposer),
                new IsUserPartOfCompetitionMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.IsUserPartOfCompetitionMessageComposer)
                )
            },
            {
                typeof(NoOwnedRoomsAlertMessageComposer),
                new NoOwnedRoomsAlertMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.NoOwnedRoomsAlertMessageComposer)
                )
            },
            {
                typeof(SecondsUntilMessageComposer),
                new SecondsUntilMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.SecondsUntilMessageComposer)
                )
            },
            #endregion

            #region Crafting
            {
                typeof(CraftableProductsMessageComposer),
                new CraftableProductsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CraftableProductsMessageComposer)
                )
            },
            {
                typeof(CraftingRecipeMessageComposer),
                new CraftingRecipeMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CraftingRecipeMessageComposer)
                )
            },
            {
                typeof(CraftingRecipesAvailableMessageComposer),
                new CraftingRecipesAvailableMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CraftingRecipesAvailableMessageComposer)
                )
            },
            {
                typeof(CraftingResultMessageComposer),
                new CraftingResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CraftingResultMessageComposer)
                )
            },
            #endregion

            #region Error
            {
                typeof(ErrorReportEventMessageComposer),
                new ErrorReportEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ErrorReportMessageComposer)
                )
            },
            #endregion

            #region Friendfurni
            {
                typeof(FriendFurniCancelLockMessageComposer),
                new FriendFurniCancelLockMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.FriendFurniCancelLockMessageComposer)
                )
            },
            {
                typeof(FriendFurniOtherLockConfirmedMessageComposer),
                new FriendFurniOtherLockConfirmedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.FriendFurniOtherLockConfirmedMessageComposer)
                )
            },
            {
                typeof(FriendFurniStartConfirmationMessageComposer),
                new FriendFurniStartConfirmationMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.FriendFurniStartConfirmationMessageComposer)
                )
            },
            #endregion

            #region Game Directory
            {
                typeof(Game2GameNotFoundMessageMessageComposer),
                new Game2GameNotFoundMessageMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2GameNotFoundMessageComposer)
                )
            },
            {
                typeof(Game2AccountGameStatusMessageMessageComposer),
                new Game2AccountGameStatusMessageMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2AccountGameStatusMessageComposer)
                )
            },
            {
                typeof(Game2GameCancelledMessageMessageComposer),
                new Game2GameCancelledMessageMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2GameCancelledMessageComposer)
                )
            },
            {
                typeof(Game2GameCreatedMessageComposer),
                new Game2GameCreatedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2GameCreatedMessageComposer)
                )
            },
            {
                typeof(Game2GameDirectoryStatusMessageMessageComposer),
                new Game2GameDirectoryStatusMessageMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2GameDirectoryStatusMessageComposer)
                )
            },
            {
                typeof(Game2GameLongDataMessageComposer),
                new Game2GameLongDataMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2GameLongDataMessageComposer)
                )
            },
            {
                typeof(Game2GameStartedMessageComposer),
                new Game2GameStartedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2GameStartedMessageComposer)
                )
            },
            {
                typeof(Game2InArenaQueueMessageMessageComposer),
                new Game2InArenaQueueMessageMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2InArenaQueueMessageComposer)
                )
            },
            {
                typeof(Game2JoiningGameFailedMessageMessageComposer),
                new Game2JoiningGameFailedMessageMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2JoiningGameFailedMessageComposer)
                )
            },
            {
                typeof(Game2StartCounterMessageMessageComposer),
                new Game2StartCounterMessageMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2StartCounterMessageComposer)
                )
            },
            {
                typeof(Game2StartingGameFailedMessageMessageComposer),
                new Game2StartingGameFailedMessageMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2StartingGameFailedMessageComposer)
                )
            },
            {
                typeof(Game2StopCounterMessageMessageComposer),
                new Game2StopCounterMessageMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2StopCounterMessageComposer)
                )
            },
            {
                typeof(Game2UserBlockedMessageMessageComposer),
                new Game2UserBlockedMessageMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2UserBlockedMessageComposer)
                )
            },
            {
                typeof(Game2UserJoinedGameMessageComposer),
                new Game2UserJoinedGameMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2UserJoinedGameMessageComposer)
                )
            },
            {
                typeof(Game2UserLeftGameMessageMessageComposer),
                new Game2UserLeftGameMessageMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2UserLeftGameMessageComposer)
                )
            },
            #endregion

            #region Game Lobby
            {
                typeof(UserGameAchievementsMessageMessageComposer),
                new UserGameAchievementsMessageMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UserGameAchievementsMessageComposer)
                )
            },
            {
                typeof(AchievementResolutionCompletedMessageComposer),
                new AchievementResolutionCompletedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.AchievementResolutionCompletedMessageComposer)
                )
            },
            {
                typeof(AchievementResolutionProgressMessageComposer),
                new AchievementResolutionProgressMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.AchievementResolutionProgressMessageComposer)
                )
            },
            {
                typeof(AchievementResolutionsMessageComposer),
                new AchievementResolutionsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.AchievementResolutionsMessageComposer)
                )
            },
            #endregion

            #region Game Snowwar Arena
            {
                typeof(Game2ArenaEnteredMessageComposer),
                new Game2ArenaEnteredMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2ArenaEnteredMessageComposer)
                )
            },
            {
                typeof(Game2EnterArenaFailedMessageComposer),
                new Game2EnterArenaFailedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2EnterArenaFailedMessageComposer)
                )
            },
            {
                typeof(Game2EnterArenaMessageComposer),
                new Game2EnterArenaMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2EnterArenaMessageComposer)
                )
            },
            {
                typeof(Game2GameChatFromPlayerMessageComposer),
                new Game2GameChatFromPlayerMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2GameChatFromPlayerMessageComposer)
                )
            },
            {
                typeof(Game2GameEndingMessageComposer),
                new Game2GameEndingMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2GameEndingMessageComposer)
                )
            },
            {
                typeof(Game2GameRejoinMessageComposer),
                new Game2GameRejoinMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2GameRejoinMessageComposer)
                )
            },
            {
                typeof(Game2PlayerExitedGameArenaMessageComposer),
                new Game2PlayerExitedGameArenaMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2PlayerExitedGameArenaMessageComposer)
                )
            },
            {
                typeof(Game2PlayerRematchesMessageComposer),
                new Game2PlayerRematchesMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2PlayerRematchesMessageComposer)
                )
            },
            {
                typeof(Game2StageEndingMessageComposer),
                new Game2StageEndingMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2StageEndingMessageComposer)
                )
            },
            {
                typeof(Game2StageLoadMessageComposer),
                new Game2StageLoadMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2StageLoadMessageComposer)
                )
            },
            {
                typeof(Game2StageRunningMessageComposer),
                new Game2StageRunningMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2StageRunningMessageComposer)
                )
            },
            {
                typeof(Game2StageStartingMessageComposer),
                new Game2StageStartingMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2StageStartingMessageComposer)
                )
            },
            {
                typeof(Game2StageStillLoadingMessageComposer),
                new Game2StageStillLoadingMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2StageStillLoadingMessageComposer)
                )
            },
            #endregion

            #region Game Snowwar Ingame
            {
                typeof(Game2FullGameStatusMessageComposer),
                new Game2FullGameStatusMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2FullGameStatusMessageComposer)
                )
            },
            {
                typeof(Game2GameStatusMessageComposer),
                new Game2GameStatusMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2GameStatusMessageComposer)
                )
            },
            #endregion

            #region Gifts
            {
                typeof(PhoneCollectionStateMessageComposer),
                new PhoneCollectionStateMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PhoneCollectionStateMessageComposer)
                )
            },
            {
                typeof(TryPhoneNumberResultMessageComposer),
                new TryPhoneNumberResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.TryPhoneNumberResultMessageComposer)
                )
            },
            {
                typeof(TryVerificationCodeResultMessageComposer),
                new TryVerificationCodeResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.TryVerificationCodeResultMessageComposer)
                )
            },
            #endregion

            #region Groupforums
            {
                typeof(ForumDataMessageComposer),
                new ForumDataMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ForumDataMessageComposer)
                )
            },
            {
                typeof(ForumThreadsMessageComposer),
                new ForumThreadsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ForumThreadsMessageComposer)
                )
            },
            {
                typeof(ForumsListMessageComposer),
                new ForumsListMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ForumsListMessageComposer)
                )
            },
            {
                typeof(PostMessageMessageComposer),
                new PostMessageMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PostMessageComposer)
                )
            },
            {
                typeof(PostThreadMessageComposer),
                new PostThreadMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PostThreadMessageComposer)
                )
            },
            {
                typeof(ThreadMessagesMessageComposer),
                new ThreadMessagesMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ThreadMessagesMessageComposer)
                )
            },
            {
                typeof(UpdateMessageMessageComposer),
                new UpdateMessageMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UpdateMessageComposer)
                )
            },
            {
                typeof(UpdateThreadMessageComposer),
                new UpdateThreadMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UpdateThreadMessageComposer)
                )
            },
            #endregion

            #region Handshake
            {
                typeof(DisconnectReasonEventMessageComposer),
                new DisconnectReasonEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.DisconnectReasonMessageComposer)
                )
            },
            {
                typeof(IdentityAccountsEventMessageComposer),
                new IdentityAccountsEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.IdentityAccountsMessageComposer)
                )
            },
            #endregion

            #region Help
            {
                typeof(CallForHelpDisabledNotifyMessageComposer),
                new CallForHelpDisabledNotifyMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CallForHelpDisabledNotifyMessageComposer)
                )
            },
            {
                typeof(CallForHelpPendingCallsDeletedMessageComposer),
                new CallForHelpPendingCallsDeletedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CallForHelpPendingCallsDeletedMessageComposer)
                )
            },
            {
                typeof(CallForHelpPendingCallsMessageComposer),
                new CallForHelpPendingCallsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CallForHelpPendingCallsMessageComposer)
                )
            },
            {
                typeof(CallForHelpReplyMessageComposer),
                new CallForHelpReplyMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CallForHelpReplyMessageComposer)
                )
            },
            {
                typeof(CallForHelpResultMessageComposer),
                new CallForHelpResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CallForHelpResultMessageComposer)
                )
            },
            {
                typeof(ChatReviewSessionDetachedMessageComposer),
                new ChatReviewSessionDetachedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ChatReviewSessionDetachedMessageComposer)
                )
            },
            {
                typeof(ChatReviewSessionOfferedToGuideMessageComposer),
                new ChatReviewSessionOfferedToGuideMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ChatReviewSessionOfferedToGuideMessageComposer)
                )
            },
            {
                typeof(ChatReviewSessionResultsMessageComposer),
                new ChatReviewSessionResultsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ChatReviewSessionResultsMessageComposer)
                )
            },
            {
                typeof(ChatReviewSessionStartedMessageComposer),
                new ChatReviewSessionStartedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ChatReviewSessionStartedMessageComposer)
                )
            },
            {
                typeof(ChatReviewSessionVotingStatusMessageComposer),
                new ChatReviewSessionVotingStatusMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ChatReviewSessionVotingStatusMessageComposer)
                )
            },
            {
                typeof(GuideOnDutyStatusMessageComposer),
                new GuideOnDutyStatusMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GuideOnDutyStatusMessageComposer)
                )
            },
            {
                typeof(GuideReportingStatusMessageComposer),
                new GuideReportingStatusMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GuideReportingStatusMessageComposer)
                )
            },
            {
                typeof(GuideSessionAttachedMessageComposer),
                new GuideSessionAttachedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GuideSessionAttachedMessageComposer)
                )
            },
            {
                typeof(GuideSessionDetachedMessageComposer),
                new GuideSessionDetachedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GuideSessionDetachedMessageComposer)
                )
            },
            {
                typeof(GuideSessionEndedMessageComposer),
                new GuideSessionEndedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GuideSessionEndedMessageComposer)
                )
            },
            {
                typeof(GuideSessionErrorMessageComposer),
                new GuideSessionErrorMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GuideSessionErrorMessageComposer)
                )
            },
            {
                typeof(GuideSessionInvitedToGuideRoomMessageComposer),
                new GuideSessionInvitedToGuideRoomMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GuideSessionInvitedToGuideRoomMessageComposer)
                )
            },
            {
                typeof(GuideSessionMessageMessageComposer),
                new GuideSessionMessageMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GuideSessionMessageComposer)
                )
            },
            {
                typeof(GuideSessionPartnerIsTypingMessageComposer),
                new GuideSessionPartnerIsTypingMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GuideSessionPartnerIsTypingMessageComposer)
                )
            },
            {
                typeof(GuideSessionRequesterRoomMessageComposer),
                new GuideSessionRequesterRoomMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GuideSessionRequesterRoomMessageComposer)
                )
            },
            {
                typeof(GuideSessionStartedMessageComposer),
                new GuideSessionStartedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GuideSessionStartedMessageComposer)
                )
            },
            {
                typeof(GuideTicketCreationResultMessageComposer),
                new GuideTicketCreationResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GuideTicketCreationResultMessageComposer)
                )
            },
            {
                typeof(GuideTicketResolutionMessageComposer),
                new GuideTicketResolutionMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GuideTicketResolutionMessageComposer)
                )
            },
            {
                typeof(IssueCloseNotificationMessageComposer),
                new IssueCloseNotificationMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.IssueCloseNotificationMessageComposer)
                )
            },
            {
                typeof(QuizDataMessageComposer),
                new QuizDataMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.QuizDataMessageComposer)
                )
            },
            {
                typeof(QuizResultsMessageComposer),
                new QuizResultsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.QuizResultsMessageComposer)
                )
            },
            #endregion

            #region Hotlooks
            {
                typeof(HotLooksMessageComposer),
                new HotLooksMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.HotLooksMessageComposer)
                )
            },
            #endregion

            #region Landingview
            {
                typeof(PromoArticlesMessageComposer),
                new PromoArticlesMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PromoArticlesMessageComposer)
                )
            },
            #endregion

            #region Landingview Votes
            {
                typeof(CommunityVoteReceivedEventMessageComposer),
                new CommunityVoteReceivedEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CommunityVoteReceivedMessageComposer)
                )
            },
            #endregion

            #region Marketplace
            {
                typeof(MarketplaceCanMakeOfferResultMessageComposer),
                new MarketplaceCanMakeOfferResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.MarketplaceCanMakeOfferResultMessageComposer)
                )
            },
            {
                typeof(MarketplaceMakeOfferResultMessageComposer),
                new MarketplaceMakeOfferResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.MarketplaceMakeOfferResultMessageComposer)
                )
            },
            {
                typeof(MarketPlaceOffersEventMessageComposer),
                new MarketPlaceOffersEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.MarketPlaceOffersMessageComposer)
                )
            },
            {
                typeof(MarketPlaceOwnOffersEventMessageComposer),
                new MarketPlaceOwnOffersEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.MarketPlaceOwnOffersMessageComposer)
                )
            },
            {
                typeof(MarketplaceBuyOfferResultEventMessageComposer),
                new MarketplaceBuyOfferResultEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.MarketplaceBuyOfferResultMessageComposer)
                )
            },
            {
                typeof(MarketplaceCancelOfferResultEventMessageComposer),
                new MarketplaceCancelOfferResultEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.MarketplaceCancelOfferResultMessageComposer)
                )
            },
            {
                typeof(MarketplaceConfigurationEventMessageComposer),
                new MarketplaceConfigurationEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.MarketplaceConfigurationMessageComposer)
                )
            },
            {
                typeof(MarketplaceItemStatsEventMessageComposer),
                new MarketplaceItemStatsEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.MarketplaceItemStatsMessageComposer)
                )
            },
            {
                typeof(MarketplaceCancelAllOffersResultMessageComposer),
                new MarketplaceCancelAllOffersResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.MarketplaceCancelAllOffersResultMessageComposer)
                )
            },
            {
                typeof(MarketplaceClearOwnHistoryResultMessageComposer),
                new MarketplaceClearOwnHistoryResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.MarketplaceClearOwnHistoryResultMessageComposer)
                )
            },
            // Build 116's private marketplace; the headers are the port's own.
            {
                typeof(PrivateMarketplaceMakeOfferResultMessageComposer),
                new PrivateMarketplaceMakeOfferResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PrivateMarketplaceMakeOfferResultMessageComposer)
                )
            },
            {
                typeof(PrivateMarketplaceOffersReceivedMessageComposer),
                new PrivateMarketplaceOffersReceivedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PrivateMarketplaceOffersReceivedMessageComposer)
                )
            },
            {
                typeof(PrivateMarketplaceOffersSentMessageComposer),
                new PrivateMarketplaceOffersSentMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PrivateMarketplaceOffersSentMessageComposer)
                )
            },
            {
                typeof(PrivateMarketplaceBuyResultMessageComposer),
                new PrivateMarketplaceBuyResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PrivateMarketplaceBuyResultMessageComposer)
                )
            },
            {
                typeof(PrivateMarketplaceCancelResultMessageComposer),
                new PrivateMarketplaceCancelResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PrivateMarketplaceCancelResultMessageComposer)
                )
            },
            #endregion

            #region Moderation
            {
                typeof(CfhChatlogEventMessageComposer),
                new CfhChatlogEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CfhChatlogMessageComposer)
                )
            },
            {
                typeof(IssueDeletedMessageComposer),
                new IssueDeletedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.IssueDeletedMessageComposer)
                )
            },
            {
                typeof(IssueInfoMessageComposer),
                new IssueInfoMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.IssueInfoMessageComposer)
                )
            },
            {
                typeof(IssuePickFailedMessageComposer),
                new IssuePickFailedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.IssuePickFailedMessageComposer)
                )
            },
            {
                typeof(ModeratorActionResultMessageComposer),
                new ModeratorActionResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ModeratorActionResultMessageComposer)
                )
            },
            {
                typeof(ModeratorCautionEventMessageComposer),
                new ModeratorCautionEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ModeratorCautionMessageComposer)
                )
            },
            {
                typeof(ModeratorInitMessageComposer),
                new ModeratorInitMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ModeratorInitMessageComposer)
                )
            },
            {
                typeof(ModeratorMessageComposer),
                new ModeratorMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ModeratorMessageComposer)
                )
            },
            {
                typeof(ModeratorRoomInfoEventMessageComposer),
                new ModeratorRoomInfoEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ModeratorRoomInfoMessageComposer)
                )
            },
            {
                typeof(ModeratorToolPreferencesEventMessageComposer),
                new ModeratorToolPreferencesEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ModeratorToolPreferencesMessageComposer)
                )
            },
            {
                typeof(ModeratorUserInfoEventMessageComposer),
                new ModeratorUserInfoEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ModeratorUserInfoMessageComposer)
                )
            },
            {
                typeof(RoomChatlogEventMessageComposer),
                new RoomChatlogEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RoomChatlogMessageComposer)
                )
            },
            {
                typeof(RoomVisitsEventMessageComposer),
                new RoomVisitsEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RoomVisitsMessageComposer)
                )
            },
            {
                typeof(BanInfoMessageComposer),
                new BanInfoMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.BanInfoMessageComposer)
                )
            },
            {
                typeof(UserBannedMessageComposer),
                new UserBannedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UserBannedMessageComposer)
                )
            },
            {
                typeof(UserChatlogEventMessageComposer),
                new UserChatlogEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UserChatlogMessageComposer)
                )
            },
            #endregion

            #region Nft
            {
                typeof(UserNftWardrobeMessageComposer),
                new UserNftWardrobeMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UserNftWardrobeMessageComposer)
                )
            },
            {
                typeof(UserNftWardrobeSelectionMessageComposer),
                new UserNftWardrobeSelectionMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UserNftWardrobeSelectionMessageComposer)
                )
            },
            #endregion

            #region Notifications
            {
                typeof(UnseenItemsEventMessageComposer),
                new UnseenItemsEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UnseenItemsMessageComposer)
                )
            },
            #endregion

            #region Nux
            {
                typeof(NewUserExperienceGiftOfferEventMessageComposer),
                new NewUserExperienceGiftOfferEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.NewUserExperienceGiftOfferMessageComposer)
                )
            },
            {
                typeof(NewUserExperienceNotCompleteEventMessageComposer),
                new NewUserExperienceNotCompleteEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.NewUserExperienceNotCompleteMessageComposer)
                )
            },
            {
                typeof(SelectInitialRoomEventMessageComposer),
                new SelectInitialRoomEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.SelectInitialRoomMessageComposer)
                )
            },
            #endregion

            #region Perk
            {
                typeof(CitizenshipVipOfferPromoEnabledEventMessageComposer),
                new CitizenshipVipOfferPromoEnabledEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CitizenshipVipOfferPromoEnabledMessageComposer)
                )
            },
            #endregion

            #region Poll
            {
                typeof(PollContentsEventMessageComposer),
                new PollContentsEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PollContentsMessageComposer)
                )
            },
            {
                typeof(PollErrorEventMessageComposer),
                new PollErrorEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PollErrorMessageComposer)
                )
            },
            {
                typeof(PollOfferEventMessageComposer),
                new PollOfferEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PollOfferMessageComposer)
                )
            },
            {
                typeof(QuestionAnsweredEventMessageComposer),
                new QuestionAnsweredEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.QuestionAnsweredMessageComposer)
                )
            },
            {
                typeof(QuestionEventMessageComposer),
                new QuestionEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.QuestionMessageComposer)
                )
            },
            {
                typeof(QuestionFinishedEventMessageComposer),
                new QuestionFinishedEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.QuestionFinishedMessageComposer)
                )
            },
            #endregion

            #region Quest
            {
                typeof(CommunityGoalHallOfFameMessageComposer),
                new CommunityGoalHallOfFameMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CommunityGoalHallOfFameMessageComposer)
                )
            },
            {
                typeof(CommunityGoalProgressMessageComposer),
                new CommunityGoalProgressMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.CommunityGoalProgressMessageComposer)
                )
            },
            {
                typeof(ConcurrentUsersGoalProgressMessageComposer),
                new ConcurrentUsersGoalProgressMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ConcurrentUsersGoalProgressMessageComposer)
                )
            },
            {
                typeof(EpicPopupMessageComposer),
                new EpicPopupMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.EpicPopupMessageComposer)
                )
            },
            {
                typeof(QuestCancelledMessageComposer),
                new QuestCancelledMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.QuestCancelledMessageComposer)
                )
            },
            {
                typeof(QuestCompletedMessageComposer),
                new QuestCompletedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.QuestCompletedMessageComposer)
                )
            },
            {
                typeof(QuestDailyMessageComposer),
                new QuestDailyMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.QuestDailyMessageComposer)
                )
            },
            {
                typeof(QuestMessageComposer),
                new QuestMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.QuestMessageComposer)
                )
            },
            {
                typeof(QuestsMessageComposer),
                new QuestsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.QuestsMessageComposer)
                )
            },
            {
                typeof(DailyTasksActiveListMessageComposer),
                new DailyTasksActiveListMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.DailyTasksActiveListMessageComposer)
                )
            },
            {
                typeof(DailyTasksTasksAddedMessageComposer),
                new DailyTasksTasksAddedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.DailyTasksTasksAddedMessageComposer)
                )
            },
            {
                typeof(DailyTasksTaskUpdateMessageComposer),
                new DailyTasksTaskUpdateMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.DailyTasksTaskUpdateMessageComposer)
                )
            },
            {
                typeof(UserHabbiconsMessageComposer),
                new UserHabbiconsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UserHabbiconsMessageComposer)
                )
            },
            {
                typeof(HabbiconShopDataMessageComposer),
                new HabbiconShopDataMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.HabbiconShopDataMessageComposer)
                )
            },
            {
                typeof(HabbiconInfoMessageComposer),
                new HabbiconInfoMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.HabbiconInfoMessageComposer)
                )
            },
            {
                typeof(UserHabbiconStatusChangedMessageComposer),
                new UserHabbiconStatusChangedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UserHabbiconStatusChangedMessageComposer)
                )
            },
            {
                typeof(RoomUseHabbiconMessageComposer),
                new RoomUseHabbiconMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RoomUseHabbiconMessageComposer)
                )
            },
            {
                typeof(RewardTracksMessageComposer),
                new RewardTracksMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RewardTracksMessageComposer)
                )
            },
            {
                typeof(RewardTrackProgressMessageComposer),
                new RewardTrackProgressMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RewardTrackProgressMessageComposer)
                )
            },
            {
                typeof(RewardTrackClaimResultMessageComposer),
                new RewardTrackClaimResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RewardTrackClaimResultMessageComposer)
                )
            },
            {
                typeof(RewardTrackPremiumPurchaseResultMessageComposer),
                new RewardTrackPremiumPurchaseResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RewardTrackPremiumPurchaseResultMessageComposer)
                )
            },
            {
                typeof(SeasonalQuestsMessageComposer),
                new SeasonalQuestsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.SeasonalQuestsMessageComposer)
                )
            },
            #endregion

            #region Roomsettings
            {
                typeof(BannedUsersFromRoomEventMessageComposer),
                new BannedUsersFromRoomEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.BannedUsersFromRoomMessageComposer)
                )
            },
            {
                typeof(FlatControllerAddedEventMessageComposer),
                new FlatControllerAddedEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.FlatControllerAddedMessageComposer)
                )
            },
            {
                typeof(FlatControllerRemovedEventMessageComposer),
                new FlatControllerRemovedEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.FlatControllerRemovedMessageComposer)
                )
            },
            {
                typeof(FlatControllersEventMessageComposer),
                new FlatControllersEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.FlatControllersMessageComposer)
                )
            },
            {
                typeof(NoSuchFlatEventMessageComposer),
                new NoSuchFlatEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.NoSuchFlatMessageComposer)
                )
            },
            {
                typeof(RoomSettingsDataEventMessageComposer),
                new RoomSettingsDataEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RoomSettingsDataMessageComposer)
                )
            },
            {
                typeof(RaidProtectionCapabilityMessageComposer),
                new RaidProtectionCapabilityMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RaidProtectionCapabilityMessageComposer)
                )
            },
            {
                typeof(RaidProtectionSettingsMessageComposer),
                new RaidProtectionSettingsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RaidProtectionSettingsMessageComposer)
                )
            },
            {
                typeof(RaidProtectionSettingsResultMessageComposer),
                new RaidProtectionSettingsResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RaidProtectionSettingsResultMessageComposer)
                )
            },
            {
                typeof(RoomSettingsErrorEventMessageComposer),
                new RoomSettingsErrorEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RoomSettingsErrorMessageComposer)
                )
            },
            {
                typeof(RoomSettingsSaveErrorEventMessageComposer),
                new RoomSettingsSaveErrorEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RoomSettingsSaveErrorMessageComposer)
                )
            },
            {
                typeof(RoomSettingsSavedEventMessageComposer),
                new RoomSettingsSavedEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RoomSettingsSavedMessageComposer)
                )
            },
            {
                typeof(ShowEnforceRoomCategoryDialogEventMessageComposer),
                new ShowEnforceRoomCategoryDialogEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ShowEnforceRoomCategoryDialogMessageComposer)
                )
            },
            {
                typeof(UserUnbannedFromRoomEventMessageComposer),
                new UserUnbannedFromRoomEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UserUnbannedFromRoomMessageComposer)
                )
            },
            #endregion

            #region Sound
            {
                typeof(JukeboxPlayListFullMessageComposer),
                new JukeboxPlayListFullMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.JukeboxPlayListFullMessageComposer)
                )
            },
            {
                typeof(JukeboxSongDisksMessageComposer),
                new JukeboxSongDisksMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.JukeboxSongDisksMessageComposer)
                )
            },
            {
                typeof(NowPlayingMessageComposer),
                new NowPlayingMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.NowPlayingMessageComposer)
                )
            },
            {
                typeof(OfficialSongIdMessageComposer),
                new OfficialSongIdMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.OfficialSongIdMessageComposer)
                )
            },
            {
                typeof(PlayListMessageComposer),
                new PlayListMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PlayListMessageComposer)
                )
            },
            {
                typeof(PlayListSongAddedMessageComposer),
                new PlayListSongAddedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PlayListSongAddedMessageComposer)
                )
            },
            {
                typeof(TraxSongInfoMessageComposer),
                new TraxSongInfoMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.TraxSongInfoMessageComposer)
                )
            },
            {
                typeof(UserSongDisksInventoryMessageComposer),
                new UserSongDisksInventoryMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UserSongDisksInventoryMessageComposer)
                )
            },
            #endregion

            #region Talent
            {
                typeof(TalentLevelUpMessageComposer),
                new TalentLevelUpMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.TalentLevelUpMessageComposer)
                )
            },
            {
                typeof(TalentTrackLevelMessageComposer),
                new TalentTrackLevelMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.TalentTrackLevelMessageComposer)
                )
            },
            {
                typeof(TalentTrackMessageComposer),
                new TalentTrackMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.TalentTrackMessageComposer)
                )
            },
            #endregion

            #region Turbo
            {
                typeof(TurboServerCapabilitiesMessage),
                new TurboServerCapabilitiesMessageSerializer(
                    ids.Outgoing(MessageComposer.TurboServerCapabilitiesMessageComposer)
                )
            },
            {
                typeof(TurboPermissionNodesMessage),
                new TurboPermissionNodesMessageSerializer(
                    ids.Outgoing(MessageComposer.TurboPermissionNodesMessageComposer)
                )
            },
            {
                typeof(TurboCommandTreeMessage),
                new TurboCommandTreeMessageSerializer(
                    ids.Outgoing(MessageComposer.TurboCommandTreeMessageComposer)
                )
            },
            {
                typeof(TurboCommandSuggestionsMessage),
                new TurboCommandSuggestionsMessageSerializer(
                    ids.Outgoing(MessageComposer.TurboCommandSuggestionsMessageComposer)
                )
            },
            {
                typeof(TurboStarterRoomCameraMessage),
                new TurboStarterRoomCameraMessageSerializer(
                    ids.Outgoing(MessageComposer.TurboStarterRoomCameraMessageComposer)
                )
            },
            {
                typeof(TurboStarterRoomPictureResultMessage),
                new TurboStarterRoomPictureResultMessageSerializer(
                    ids.Outgoing(MessageComposer.TurboStarterRoomPictureResultMessageComposer)
                )
            },
            {
                typeof(TurboNoticeMessage),
                new TurboNoticeMessageSerializer(
                    ids.Outgoing(MessageComposer.TurboNoticeMessageComposer)
                )
            },
            {
                typeof(TurboClientModulesMessage),
                new TurboClientModulesMessageSerializer(
                    ids.Outgoing(MessageComposer.TurboClientModulesMessageComposer)
                )
            },
            {
                typeof(TurboPluginMessagesMessage),
                new TurboPluginMessagesMessageSerializer(
                    ids.Outgoing(MessageComposer.TurboPluginMessagesMessageComposer)
                )
            },
            {
                typeof(TurboWebSessionMessage),
                new TurboWebSessionMessageSerializer(
                    ids.Outgoing(MessageComposer.TurboWebSessionMessageComposer)
                )
            },
            #endregion

            #region Userclassification
            {
                typeof(UserClassificationMessageComposer),
                new UserClassificationMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UserClassificationMessageComposer)
                )
            },
            #endregion

            #region Users
            {
                typeof(GroupDetailsChangedMessageComposer),
                new GroupDetailsChangedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GroupDetailsChangedMessageComposer)
                )
            },
            {
                typeof(GroupMembershipRequestedMessageComposer),
                new GroupMembershipRequestedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GroupMembershipRequestedMessageComposer)
                )
            },
            {
                typeof(GuildCreatedMessageComposer),
                new GuildCreatedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GuildCreatedMessageComposer)
                )
            },
            {
                typeof(GuildCreationInfoMessageComposer),
                new GuildCreationInfoMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GuildCreationInfoMessageComposer)
                )
            },
            {
                typeof(GuildEditFailedMessageComposer),
                new GuildEditFailedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GuildEditFailedMessageComposer)
                )
            },
            {
                typeof(GuildEditInfoMessageComposer),
                new GuildEditInfoMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GuildEditInfoMessageComposer)
                )
            },
            {
                typeof(GuildEditorDataMessageComposer),
                new GuildEditorDataMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GuildEditorDataMessageComposer)
                )
            },
            {
                typeof(GroupsOverviewMessageComposer),
                new GroupsOverviewMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GroupsOverviewMessageComposer)
                )
            },
            {
                typeof(GroupInvitationActionResultMessageComposer),
                new GroupInvitationActionResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GroupInvitationActionResultMessageComposer)
                )
            },
            {
                typeof(GroupInvitationUpdateMessageComposer),
                new GroupInvitationUpdateMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GroupInvitationUpdateMessageComposer)
                )
            },
            {
                typeof(GroupInvitationCountMessageComposer),
                new GroupInvitationCountMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GroupInvitationCountMessageComposer)
                )
            },
            {
                typeof(GroupInvitationModeMessageComposer),
                new GroupInvitationModeMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GroupInvitationModeMessageComposer)
                )
            },
            {
                typeof(GroupInviteResultMessageComposer),
                new GroupInviteResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GroupInviteResultMessageComposer)
                )
            },
            {
                typeof(GuildMemberFurniCountInHQMessageComposer),
                new GuildMemberFurniCountInHQMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GuildMemberFurniCountInHQMessageComposer)
                )
            },
            {
                typeof(GuildMemberMgmtFailedMessageComposer),
                new GuildMemberMgmtFailedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GuildMemberMgmtFailedMessageComposer)
                )
            },
            {
                typeof(GuildMembersMessageComposer),
                new GuildMembersMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GuildMembersMessageComposer)
                )
            },
            {
                typeof(GuildMembershipRejectedMessageComposer),
                new GuildMembershipRejectedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GuildMembershipRejectedMessageComposer)
                )
            },
            {
                typeof(GuildMembershipUpdatedMessageComposer),
                new GuildMembershipUpdatedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GuildMembershipUpdatedMessageComposer)
                )
            },
            {
                typeof(GuildMembershipsMessageComposer),
                new GuildMembershipsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.GuildMembershipsMessageComposer)
                )
            },
            {
                typeof(HabboGroupBadgesMessageComposer),
                new HabboGroupBadgesMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.HabboGroupBadgesMessageComposer)
                )
            },
            {
                typeof(HabboGroupDeactivatedMessageComposer),
                new HabboGroupDeactivatedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.HabboGroupDeactivatedMessageComposer)
                )
            },
            {
                typeof(HabboGroupDetailsMessageComposer),
                new HabboGroupDetailsMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.HabboGroupDetailsMessageComposer)
                )
            },
            {
                typeof(HabboGroupJoinFailedMessageComposer),
                new HabboGroupJoinFailedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.HabboGroupJoinFailedMessageComposer)
                )
            },
            {
                typeof(BadgeLeaderboardResultMessageComposer),
                new BadgeLeaderboardResultMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.BadgeLeaderboardResultMessageComposer)
                )
            },
            {
                typeof(HabboUserBadgesMessageComposer),
                new HabboUserBadgesMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.HabboUserBadgesMessageComposer)
                )
            },
            {
                typeof(HandItemReceivedMessageComposer),
                new HandItemReceivedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.HandItemReceivedMessageComposer)
                )
            },
            {
                typeof(InClientLinkMessageComposer),
                new InClientLinkMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.InClientLinkMessageComposer)
                )
            },
            {
                typeof(PetRespectNotificationEventMessageComposer),
                new PetRespectNotificationEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PetRespectNotificationMessageComposer)
                )
            },
            {
                typeof(PetSupplementedNotificationEventMessageComposer),
                new PetSupplementedNotificationEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.PetSupplementedNotificationMessageComposer)
                )
            },
            {
                typeof(RespectNotificationMessageComposer),
                new RespectNotificationMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.RespectNotificationMessageComposer)
                )
            },
            {
                typeof(ScrSendKickbackInfoMessageComposer),
                new ScrSendKickbackInfoMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.ScrSendKickbackInfoMessageComposer)
                )
            },
            {
                typeof(UserNameChangedMessageComposer),
                new UserNameChangedMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.UserNameChangedMessageComposer)
                )
            },
            #endregion

            #region Game Score
            {
                typeof(WeeklyGameRewardEventMessageComposer),
                new WeeklyGameRewardEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WeeklyGameRewardMessageComposer)
                )
            },
            {
                typeof(WeeklyGameRewardWinnersEventMessageComposer),
                new WeeklyGameRewardWinnersEventMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.WeeklyGameRewardWinnersMessageComposer)
                )
            },
            {
                typeof(Game2TotalLeaderboardMessageComposer),
                new Game2TotalLeaderboardMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2TotalLeaderboardMessageComposer)
                )
            },
            {
                typeof(Game2WeeklyLeaderboardMessageComposer),
                new Game2WeeklyLeaderboardMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2WeeklyLeaderboardMessageComposer)
                )
            },
            {
                typeof(Game2FriendsLeaderboardMessageComposer),
                new Game2FriendsLeaderboardMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2FriendsLeaderboardMessageComposer)
                )
            },
            {
                typeof(Game2WeeklyFriendsLeaderboardMessageComposer),
                new Game2WeeklyFriendsLeaderboardMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2WeeklyFriendsLeaderboardMessageComposer)
                )
            },
            {
                typeof(Game2TotalGroupLeaderboardMessageComposer),
                new Game2TotalGroupLeaderboardMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2TotalGroupLeaderboardMessageComposer)
                )
            },
            {
                typeof(Game2WeeklyGroupLeaderboardMessageComposer),
                new Game2WeeklyGroupLeaderboardMessageComposerSerializer(
                    ids.Outgoing(MessageComposer.Game2WeeklyGroupLeaderboardMessageComposer)
                )
            },
            #endregion
        }.ToFrozenDictionary();
    #endregion

    #region Client features
    // What replaces a serializer above for a client that named the feature in its hello
    // (docs/client-features.md). The header is the same; only the layout differs.
    public IReadOnlyDictionary<
        string,
        IReadOnlyDictionary<Type, ISerializer>
    > FeatureSerializers { get; } =
        new Dictionary<string, IReadOnlyDictionary<Type, ISerializer>>
        {
            {
                // Build 116's layout of the room's user packets: a real user's collectibles in
                // Users, and one more integer in each entry of UserUpdate.
                ClientFeatures.AVATAR_COLLECTIBLES,
                new Dictionary<Type, ISerializer>
                {
                    {
                        typeof(UsersMessageComposer),
                        new UsersMessageComposerSerializer(
                            ids.Outgoing(MessageComposer.UsersMessageComposer),
                            avatarCollectibles: true
                        )
                    },
                    {
                        typeof(UserUpdateMessageComposer),
                        new UserUpdateMessageComposerSerializer(
                            ids.Outgoing(MessageComposer.UserUpdateMessageComposer),
                            avatarCollectibles: true
                        )
                    },
                }.ToFrozenDictionary()
            },
            {
                // Every packet whose PetData the client reads with the room. Build 128 reads the
                // respect notification's without it, so that one has the plain layout only.
                ClientFeatures.PET_INVENTORY_LOCATIONS,
                new Dictionary<Type, ISerializer>
                {
                    {
                        typeof(PetInventoryEventMessageComposer),
                        new PetInventoryEventMessageComposerSerializer(
                            ids.Outgoing(MessageComposer.PetInventoryMessageComposer),
                            withLocations: true
                        )
                    },
                    {
                        typeof(PetAddedToInventoryEventMessageComposer),
                        new PetAddedToInventoryEventMessageComposerSerializer(
                            ids.Outgoing(MessageComposer.PetAddedToInventoryMessageComposer),
                            withLocations: true
                        )
                    },
                    {
                        typeof(PetReceivedMessageComposer),
                        new PetReceivedMessageComposerSerializer(
                            ids.Outgoing(MessageComposer.PetReceivedMessageComposer),
                            withLocations: true
                        )
                    },
                }.ToFrozenDictionary()
            },
            {
                ClientFeatures.AVATAR_MANAGEMENT,
                new Dictionary<Type, ISerializer>
                {
                    {
                        typeof(UserObjectMessage),
                        new UserObjectMessageSerializer(
                            ids.Outgoing(MessageComposer.UserObjectMessageComposer),
                            avatarManagement: true
                        )
                    },
                }.ToFrozenDictionary()
            },
            {
                ClientFeatures.AVATAR_ROSTER_CAPACITY,
                new Dictionary<Type, ISerializer>
                {
                    {
                        typeof(AvatarListMessageComposer),
                        new AvatarListMessageComposerSerializer(
                            ids.Outgoing(MessageComposer.AvatarListMessageComposer),
                            rosterCapacity: true
                        )
                    },
                }.ToFrozenDictionary()
            },
            {
                ClientFeatures.ROOM_DIMMER_LIGHTS,
                new Dictionary<Type, ISerializer>
                {
                    {
                        typeof(RoomDimmerPresetsMessageComposer),
                        new RoomDimmerPresetsMessageComposerSerializer(
                            ids.Outgoing(MessageComposer.RoomDimmerPresetsMessageComposer),
                            keepFurnitureLights: true
                        )
                    },
                }.ToFrozenDictionary()
            },
            {
                ClientFeatures.TRAX_PLAYLIST_MACHINE_ID,
                new Dictionary<Type, ISerializer>
                {
                    {
                        typeof(PlayListMessageComposer),
                        new PlayListMessageComposerSerializer(
                            ids.Outgoing(MessageComposer.PlayListMessageComposer),
                            machineId: true
                        )
                    },
                }.ToFrozenDictionary()
            },
        }.ToFrozenDictionary(StringComparer.Ordinal);
    #endregion
}

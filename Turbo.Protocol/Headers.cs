namespace Turbo.Protocol;

/// <summary>
/// Every packet the server reads, by name. A name has no header of its own: the hotel's packet
/// manifest gives it one (<see cref="PacketIdMap"/>).
/// </summary>
internal static class MessageEvent
{
    #region Incoming
    public const string AcceptFriendMessageEvent = nameof(AcceptFriendMessageEvent);
    public const string AcceptQuestMessageEvent = nameof(AcceptQuestMessageEvent);
    public const string AcceptTradingMessageEvent = nameof(AcceptTradingMessageEvent);
    public const string ActivateQuestMessageEvent = nameof(ActivateQuestMessageEvent);
    public const string AddAdminRightsToMemberMessageEvent = nameof(
        AddAdminRightsToMemberMessageEvent
    );
    public const string AddFavouriteRoomMessageEvent = nameof(AddFavouriteRoomMessageEvent);
    public const string AddItemsToTradeMessageEvent = nameof(AddItemsToTradeMessageEvent);
    public const string AddItemToTradeMessageEvent = nameof(AddItemToTradeMessageEvent);
    public const string AddJukeboxDiskMessageEvent = nameof(AddJukeboxDiskMessageEvent);
    public const string AddNftToTradeMessageEvent = nameof(AddNftToTradeMessageEvent);
    public const string AddSpamWallPostItMessageEvent = nameof(AddSpamWallPostItMessageEvent);
    public const string AddToCustomFilterMessageEvent = nameof(AddToCustomFilterMessageEvent);
    public const string AmbassadorAlertMessageEvent = nameof(AmbassadorAlertMessageEvent);
    public const string AppealCfhMessageEvent = nameof(AppealCfhMessageEvent);
    public const string ApplySnapshotMessageEvent = nameof(ApplySnapshotMessageEvent);
    public const string ApproveAllMembershipRequestsMessageEvent = nameof(
        ApproveAllMembershipRequestsMessageEvent
    );
    public const string ApproveMembershipRequestMessageEvent = nameof(
        ApproveMembershipRequestMessageEvent
    );
    public const string ApproveNameMessageEvent = nameof(ApproveNameMessageEvent);
    public const string AssignRightsMessageEvent = nameof(AssignRightsMessageEvent);
    public const string AvatarEffectActivatedMessageEvent = nameof(
        AvatarEffectActivatedMessageEvent
    );
    public const string AvatarEffectSelectedMessageEvent = nameof(AvatarEffectSelectedMessageEvent);
    public const string AvatarExpressionMessageEvent = nameof(AvatarExpressionMessageEvent);
    public const string BanUserWithDurationMessageEvent = nameof(BanUserWithDurationMessageEvent);
    public const string BlockListInitMessageEvent = nameof(BlockListInitMessageEvent);
    public const string BlockUserMessageEvent = nameof(BlockUserMessageEvent);
    public const string BreedPetsMessageEvent = nameof(BreedPetsMessageEvent);
    public const string BuildersClubPlaceRoomItemMessageEvent = nameof(
        BuildersClubPlaceRoomItemMessageEvent
    );
    public const string BuildersClubPlaceWallItemMessageEvent = nameof(
        BuildersClubPlaceWallItemMessageEvent
    );
    public const string BuildersClubQueryFurniCountMessageEvent = nameof(
        BuildersClubQueryFurniCountMessageEvent
    );
    public const string BuyHabbiconCollectionMessageEvent = nameof(
        BuyHabbiconCollectionMessageEvent
    );
    public const string BuyHabbiconMessageEvent = nameof(BuyHabbiconMessageEvent);
    public const string BuyMarketplaceOfferMessageEvent = nameof(BuyMarketplaceOfferMessageEvent);
    public const string BuyMarketplaceTokensMessageEvent = nameof(BuyMarketplaceTokensMessageEvent);
    public const string BuyPrivateMarketplaceOfferMessageEvent = nameof(
        BuyPrivateMarketplaceOfferMessageEvent
    );
    public const string CallForHelpMessageEvent = nameof(CallForHelpMessageEvent);
    public const string CallForHelpFromForumMessageMessageEvent = nameof(
        CallForHelpFromForumMessageMessageEvent
    );
    public const string CallForHelpFromForumThreadMessageEvent = nameof(
        CallForHelpFromForumThreadMessageEvent
    );
    public const string CallForHelpFromIMMessageEvent = nameof(CallForHelpFromIMMessageEvent);
    public const string CallForHelpFromPhotoMessageEvent = nameof(CallForHelpFromPhotoMessageEvent);
    public const string CallForHelpFromSelfieMessageEvent = nameof(
        CallForHelpFromSelfieMessageEvent
    );
    public const string CancelAllMarketplaceOffersMessageEvent = nameof(
        CancelAllMarketplaceOffersMessageEvent
    );
    public const string CancelEventMessageEvent = nameof(CancelEventMessageEvent);
    public const string CancelGroupInvitationMessageEvent = nameof(
        CancelGroupInvitationMessageEvent
    );
    public const string CancelMarketplaceOfferMessageEvent = nameof(
        CancelMarketplaceOfferMessageEvent
    );
    public const string CancelPetBreedingMessageEvent = nameof(CancelPetBreedingMessageEvent);
    public const string CancelPrivateMarketplaceOfferMessageEvent = nameof(
        CancelPrivateMarketplaceOfferMessageEvent
    );
    public const string CancelQuestMessageEvent = nameof(CancelQuestMessageEvent);
    public const string CancelTypingMessageEvent = nameof(CancelTypingMessageEvent);
    public const string CanCreateRoomMessageEvent = nameof(CanCreateRoomMessageEvent);
    public const string ChangeEmailMessageEvent = nameof(ChangeEmailMessageEvent);
    public const string ChangeMottoMessageEvent = nameof(ChangeMottoMessageEvent);
    public const string ChangePostureMessageEvent = nameof(ChangePostureMessageEvent);
    public const string ChangeQueueMessageEvent = nameof(ChangeQueueMessageEvent);
    public const string ChangeUserNameMessageEvent = nameof(ChangeUserNameMessageEvent);
    public const string ChangeUserNameInRoomMessageEvent = nameof(ChangeUserNameInRoomMessageEvent);
    public const string ChatMessageEvent = nameof(ChatMessageEvent);
    public const string ChatReviewGuideDecidesOnOfferMessageEvent = nameof(
        ChatReviewGuideDecidesOnOfferMessageEvent
    );
    public const string ChatReviewGuideDetachedMessageEvent = nameof(
        ChatReviewGuideDetachedMessageEvent
    );
    public const string ChatReviewGuideVoteMessageEvent = nameof(ChatReviewGuideVoteMessageEvent);
    public const string ChatReviewSessionCreateMessageEvent = nameof(
        ChatReviewSessionCreateMessageEvent
    );
    public const string CheckUserNameMessageEvent = nameof(CheckUserNameMessageEvent);
    public const string ClaimDailyTaskMessageEvent = nameof(ClaimDailyTaskMessageEvent);
    public const string ClaimHabbiconMessageEvent = nameof(ClaimHabbiconMessageEvent);
    public const string ClaimNftClaimsMessageEvent = nameof(ClaimNftClaimsMessageEvent);
    public const string ClaimProductMessageEvent = nameof(ClaimProductMessageEvent);
    public const string ClaimRewardTrackPrizeMessageEvent = nameof(
        ClaimRewardTrackPrizeMessageEvent
    );
    public const string ClearMarketplaceOwnHistoryMessageEvent = nameof(
        ClearMarketplaceOwnHistoryMessageEvent
    );
    public const string ClickCharacterMessageEvent = nameof(ClickCharacterMessageEvent);
    public const string ClickFurniMessageEvent = nameof(ClickFurniMessageEvent);
    public const string ClientHelloMessageEvent = nameof(ClientHelloMessageEvent);
    public const string CloseChestMessageEvent = nameof(CloseChestMessageEvent);
    public const string CloseIssueDefaultActionMessageEvent = nameof(
        CloseIssueDefaultActionMessageEvent
    );
    public const string CloseIssuesMessageEvent = nameof(CloseIssuesMessageEvent);
    public const string CloseTradingMessageEvent = nameof(CloseTradingMessageEvent);
    public const string CommandBotMessageEvent = nameof(CommandBotMessageEvent);
    public const string CommunityGoalVoteMessageEvent = nameof(CommunityGoalVoteMessageEvent);
    public const string CompetitionRoomsSearchMessageEvent = nameof(
        CompetitionRoomsSearchMessageEvent
    );
    public const string CompleteDiffieHandshakeMessageEvent = nameof(
        CompleteDiffieHandshakeMessageEvent
    );
    public const string CompostPlantMessageEvent = nameof(CompostPlantMessageEvent);
    public const string ConfirmAcceptTradingMessageEvent = nameof(ConfirmAcceptTradingMessageEvent);
    public const string ConfirmDeclineTradingMessageEvent = nameof(
        ConfirmDeclineTradingMessageEvent
    );
    public const string ConfirmPetBreedingMessageEvent = nameof(ConfirmPetBreedingMessageEvent);
    public const string ControlYoutubeDisplayPlaybackMessageEvent = nameof(
        ControlYoutubeDisplayPlaybackMessageEvent
    );
    public const string ConvertGlobalRoomIdMessageEvent = nameof(ConvertGlobalRoomIdMessageEvent);
    public const string CraftMessageEvent = nameof(CraftMessageEvent);
    public const string CraftSecretMessageEvent = nameof(CraftSecretMessageEvent);
    public const string CreateAvatarMessageEvent = nameof(CreateAvatarMessageEvent);
    public const string CreateFlatMessageEvent = nameof(CreateFlatMessageEvent);
    public const string CreateGuildMessageEvent = nameof(CreateGuildMessageEvent);
    public const string CreditFurniRedeemMessageEvent = nameof(CreditFurniRedeemMessageEvent);
    public const string CreditVaultStatusMessageEvent = nameof(CreditVaultStatusMessageEvent);
    public const string CustomizeAvatarWithFurniMessageEvent = nameof(
        CustomizeAvatarWithFurniMessageEvent
    );
    public const string CustomizePetWithFurniMessageEvent = nameof(
        CustomizePetWithFurniMessageEvent
    );
    public const string DanceMessageEvent = nameof(DanceMessageEvent);
    public const string DeactivateGuildMessageEvent = nameof(DeactivateGuildMessageEvent);
    public const string DeclineFriendMessageEvent = nameof(DeclineFriendMessageEvent);
    public const string DefaultSanctionMessageEvent = nameof(DefaultSanctionMessageEvent);
    public const string DeleteFavouriteRoomMessageEvent = nameof(DeleteFavouriteRoomMessageEvent);
    public const string DeletePendingCallsForHelpMessageEvent = nameof(
        DeletePendingCallsForHelpMessageEvent
    );
    public const string DeleteRoomMessageEvent = nameof(DeleteRoomMessageEvent);
    public const string DeselectFavouriteHabboGroupMessageEvent = nameof(
        DeselectFavouriteHabboGroupMessageEvent
    );
    public const string DiceOffMessageEvent = nameof(DiceOffMessageEvent);
    public const string DisconnectMessageEvent = nameof(DisconnectMessageEvent);
    public const string DropCarryItemMessageEvent = nameof(DropCarryItemMessageEvent);
    public const string EditEventMessageEvent = nameof(EditEventMessageEvent);
    public const string EnterOneWayDoorMessageEvent = nameof(EnterOneWayDoorMessageEvent);
    public const string EventLogMessageEvent = nameof(EventLogMessageEvent);
    public const string ExtendRentOrBuyoutFurniMessageEvent = nameof(
        ExtendRentOrBuyoutFurniMessageEvent
    );
    public const string ExtendRentOrBuyoutStripItemMessageEvent = nameof(
        ExtendRentOrBuyoutStripItemMessageEvent
    );
    public const string FavoriteHabbiconMessageEvent = nameof(FavoriteHabbiconMessageEvent);
    public const string FindNewFriendsMessageEvent = nameof(FindNewFriendsMessageEvent);
    public const string FollowFriendMessageEvent = nameof(FollowFriendMessageEvent);
    public const string ForwardToACompetitionRoomMessageEvent = nameof(
        ForwardToACompetitionRoomMessageEvent
    );
    public const string ForwardToARandomPromotedRoomMessageEvent = nameof(
        ForwardToARandomPromotedRoomMessageEvent
    );
    public const string ForwardToASubmittableRoomMessageEvent = nameof(
        ForwardToASubmittableRoomMessageEvent
    );
    public const string ForwardToRandomCompetitionRoomMessageEvent = nameof(
        ForwardToRandomCompetitionRoomMessageEvent
    );
    public const string ForwardToSomeRoomMessageEvent = nameof(ForwardToSomeRoomMessageEvent);
    public const string FriendFurniConfirmLockMessageEvent = nameof(
        FriendFurniConfirmLockMessageEvent
    );
    public const string FriendListUpdateMessageEvent = nameof(FriendListUpdateMessageEvent);
    public const string FriendRequestQuestCompleteMessageEvent = nameof(
        FriendRequestQuestCompleteMessageEvent
    );
    public const string Game2CheckGameDirectoryStatusMessageEvent = nameof(
        Game2CheckGameDirectoryStatusMessageEvent
    );
    public const string Game2ExitGameMessageEvent = nameof(Game2ExitGameMessageEvent);
    public const string Game2GameChatMessageEvent = nameof(Game2GameChatMessageEvent);
    public const string Game2GetAccountGameStatusMessageEvent = nameof(
        Game2GetAccountGameStatusMessageEvent
    );
    public const string Game2GetFriendsLeaderboardMessageEvent = nameof(
        Game2GetFriendsLeaderboardMessageEvent
    );
    public const string Game2GetTotalGroupLeaderboardMessageEvent = nameof(
        Game2GetTotalGroupLeaderboardMessageEvent
    );
    public const string Game2GetTotalLeaderboardMessageEvent = nameof(
        Game2GetTotalLeaderboardMessageEvent
    );
    public const string Game2GetWeeklyFriendsLeaderboardMessageEvent = nameof(
        Game2GetWeeklyFriendsLeaderboardMessageEvent
    );
    public const string Game2GetWeeklyGroupLeaderboardMessageEvent = nameof(
        Game2GetWeeklyGroupLeaderboardMessageEvent
    );
    public const string Game2GetWeeklyLeaderboardMessageEvent = nameof(
        Game2GetWeeklyLeaderboardMessageEvent
    );
    public const string Game2LeaveGameMessageEvent = nameof(Game2LeaveGameMessageEvent);
    public const string Game2LoadStageReadyMessageEvent = nameof(Game2LoadStageReadyMessageEvent);
    public const string Game2MakeSnowballMessageEvent = nameof(Game2MakeSnowballMessageEvent);
    public const string Game2PlayAgainMessageEvent = nameof(Game2PlayAgainMessageEvent);
    public const string Game2QuickJoinGameMessageEvent = nameof(Game2QuickJoinGameMessageEvent);
    public const string Game2RequestFullStatusUpdateMessageEvent = nameof(
        Game2RequestFullStatusUpdateMessageEvent
    );
    public const string Game2SetUserMoveTargetMessageEvent = nameof(
        Game2SetUserMoveTargetMessageEvent
    );
    public const string Game2StartSnowWarMessageEvent = nameof(Game2StartSnowWarMessageEvent);
    public const string Game2ThrowSnowballAtHumanMessageEvent = nameof(
        Game2ThrowSnowballAtHumanMessageEvent
    );
    public const string Game2ThrowSnowballAtPositionMessageEvent = nameof(
        Game2ThrowSnowballAtPositionMessageEvent
    );
    public const string GetAchievementsMessageEvent = nameof(GetAchievementsMessageEvent);
    public const string GetAvatarListMessageEvent = nameof(GetAvatarListMessageEvent);
    public const string GetBadgeInfoMessageEvent = nameof(GetBadgeInfoMessageEvent);
    public const string GetBadgeLeaderboardMessageEvent = nameof(GetBadgeLeaderboardMessageEvent);
    public const string GetBadgePointLimitsMessageEvent = nameof(GetBadgePointLimitsMessageEvent);
    public const string GetBadgesMessageEvent = nameof(GetBadgesMessageEvent);
    public const string GetBannedUsersFromRoomMessageEvent = nameof(
        GetBannedUsersFromRoomMessageEvent
    );
    public const string GetBonusRareInfoMessageEvent = nameof(GetBonusRareInfoMessageEvent);
    public const string GetBotCommandConfigurationDataMessageEvent = nameof(
        GetBotCommandConfigurationDataMessageEvent
    );
    public const string GetBotInventoryMessageEvent = nameof(GetBotInventoryMessageEvent);
    public const string GetBundleDiscountRulesetMessageEvent = nameof(
        GetBundleDiscountRulesetMessageEvent
    );
    public const string GetCatalogIndexMessageEvent = nameof(GetCatalogIndexMessageEvent);
    public const string GetCatalogPageMessageEvent = nameof(GetCatalogPageMessageEvent);
    public const string GetCatalogPageWithEarliestExpiryMessageEvent = nameof(
        GetCatalogPageWithEarliestExpiryMessageEvent
    );
    public const string GetCfhChatlogMessageEvent = nameof(GetCfhChatlogMessageEvent);
    public const string GetCfhMyReportStatusMessageEvent = nameof(GetCfhMyReportStatusMessageEvent);
    public const string GetClubGiftMessageEvent = nameof(GetClubGiftMessageEvent);
    public const string GetClubOffersMessageEvent = nameof(GetClubOffersMessageEvent);
    public const string GetCollectibleMintableItemTypesMessageEvent = nameof(
        GetCollectibleMintableItemTypesMessageEvent
    );
    public const string GetCollectibleMintingEnabledMessageEvent = nameof(
        GetCollectibleMintingEnabledMessageEvent
    );
    public const string GetCollectibleMintTokensMessageEvent = nameof(
        GetCollectibleMintTokensMessageEvent
    );
    public const string GetCollectibleWalletAddressesMessageEvent = nameof(
        GetCollectibleWalletAddressesMessageEvent
    );
    public const string GetCollectorScoreMessageEvent = nameof(GetCollectorScoreMessageEvent);
    public const string GetCommunityGoalHallOfFameMessageEvent = nameof(
        GetCommunityGoalHallOfFameMessageEvent
    );
    public const string GetCommunityGoalProgressMessageEvent = nameof(
        GetCommunityGoalProgressMessageEvent
    );
    public const string GetConcurrentUsersGoalProgressMessageEvent = nameof(
        GetConcurrentUsersGoalProgressMessageEvent
    );
    public const string GetConcurrentUsersRewardMessageEvent = nameof(
        GetConcurrentUsersRewardMessageEvent
    );
    public const string GetCraftableProductsMessageEvent = nameof(GetCraftableProductsMessageEvent);
    public const string GetCraftingRecipeMessageEvent = nameof(GetCraftingRecipeMessageEvent);
    public const string GetCraftingRecipesAvailableMessageEvent = nameof(
        GetCraftingRecipesAvailableMessageEvent
    );
    public const string GetCreditsInfoMessageEvent = nameof(GetCreditsInfoMessageEvent);
    public const string GetCurrentTimingCodeMessageEvent = nameof(GetCurrentTimingCodeMessageEvent);
    public const string GetCustomFilterMessageEvent = nameof(GetCustomFilterMessageEvent);
    public const string GetCustomRoomFilterMessageEvent = nameof(GetCustomRoomFilterMessageEvent);
    public const string GetDailyQuestMessageEvent = nameof(GetDailyQuestMessageEvent);
    public const string GetDailyTasksMessageEvent = nameof(GetDailyTasksMessageEvent);
    public const string GetDiscordPreferencesMessageEvent = nameof(
        GetDiscordPreferencesMessageEvent
    );
    public const string GetEmailStatusMessageEvent = nameof(GetEmailStatusMessageEvent);
    public const string GetExtendedProfileByNameMessageEvent = nameof(
        GetExtendedProfileByNameMessageEvent
    );
    public const string GetExtendedProfileMessageEvent = nameof(GetExtendedProfileMessageEvent);
    public const string GetFlatControllersMessageEvent = nameof(GetFlatControllersMessageEvent);
    public const string GetForumsListMessageEvent = nameof(GetForumsListMessageEvent);
    public const string GetForumStatsMessageEvent = nameof(GetForumStatsMessageEvent);
    public const string GetFriendRequestsMessageEvent = nameof(GetFriendRequestsMessageEvent);
    public const string GetFriendsWeeklyCompetitiveLeaderboardMessageEvent = nameof(
        GetFriendsWeeklyCompetitiveLeaderboardMessageEvent
    );
    public const string GetFurnitureAliasesMessageEvent = nameof(GetFurnitureAliasesMessageEvent);
    public const string GetGiftWrappingConfigurationMessageEvent = nameof(
        GetGiftWrappingConfigurationMessageEvent
    );
    public const string GetGroupInvitationModeMessageEvent = nameof(
        GetGroupInvitationModeMessageEvent
    );
    public const string GetGroupsOverviewMessageEvent = nameof(GetGroupsOverviewMessageEvent);
    public const string GetGuestRoomMessageEvent = nameof(GetGuestRoomMessageEvent);
    public const string GetGuideReportingStatusMessageEvent = nameof(
        GetGuideReportingStatusMessageEvent
    );
    public const string GetGuildCreationInfoMessageEvent = nameof(GetGuildCreationInfoMessageEvent);
    public const string GetGuildEditInfoMessageEvent = nameof(GetGuildEditInfoMessageEvent);
    public const string GetGuildEditorDataMessageEvent = nameof(GetGuildEditorDataMessageEvent);
    public const string GetGuildFurniContextMenuInfoMessageEvent = nameof(
        GetGuildFurniContextMenuInfoMessageEvent
    );
    public const string GetGuildMembersMessageEvent = nameof(GetGuildMembersMessageEvent);
    public const string GetGuildMembershipsMessageEvent = nameof(GetGuildMembershipsMessageEvent);
    public const string GetHabbiconInfoMessageEvent = nameof(GetHabbiconInfoMessageEvent);
    public const string GetHabbiconShopDataMessageEvent = nameof(GetHabbiconShopDataMessageEvent);
    public const string GetHabboClubExtendOfferMessageEvent = nameof(
        GetHabboClubExtendOfferMessageEvent
    );
    public const string GetHabboGroupBadgesMessageEvent = nameof(GetHabboGroupBadgesMessageEvent);
    public const string GetHabboGroupDetailsMessageEvent = nameof(GetHabboGroupDetailsMessageEvent);
    public const string GetHotLooksMessageEvent = nameof(GetHotLooksMessageEvent);
    public const string GetIgnoredUsersMessageEvent = nameof(GetIgnoredUsersMessageEvent);
    public const string GetInterstitialMessageEvent = nameof(GetInterstitialMessageEvent);
    public const string GetIsBadgeRequestFulfilledMessageEvent = nameof(
        GetIsBadgeRequestFulfilledMessageEvent
    );
    public const string GetIsOfferGiftableMessageEvent = nameof(GetIsOfferGiftableMessageEvent);
    public const string GetIsUserPartOfCompetitionMessageEvent = nameof(
        GetIsUserPartOfCompetitionMessageEvent
    );
    public const string GetItemDataMessageEvent = nameof(GetItemDataMessageEvent);
    public const string GetJukeboxPlayListMessageEvent = nameof(GetJukeboxPlayListMessageEvent);
    public const string GetLimitedOfferAppearingNextMessageEvent = nameof(
        GetLimitedOfferAppearingNextMessageEvent
    );
    public const string GetMarketplaceCanMakeOfferMessageEvent = nameof(
        GetMarketplaceCanMakeOfferMessageEvent
    );
    public const string GetMarketplaceConfigurationMessageEvent = nameof(
        GetMarketplaceConfigurationMessageEvent
    );
    public const string GetMarketplaceItemStatsMessageEvent = nameof(
        GetMarketplaceItemStatsMessageEvent
    );
    public const string GetMarketplaceOffersMessageEvent = nameof(GetMarketplaceOffersMessageEvent);
    public const string GetMarketplaceOwnOffersMessageEvent = nameof(
        GetMarketplaceOwnOffersMessageEvent
    );
    public const string GetMemberGuildItemCountMessageEvent = nameof(
        GetMemberGuildItemCountMessageEvent
    );
    public const string GetMessagesMessageEvent = nameof(GetMessagesMessageEvent);
    public const string GetMessengerHistoryMessageEvent = nameof(GetMessengerHistoryMessageEvent);
    public const string GetMintTokenOffersMessageEvent = nameof(GetMintTokenOffersMessageEvent);
    public const string GetModeratorRoomInfoMessageEvent = nameof(GetModeratorRoomInfoMessageEvent);
    public const string GetModeratorUserInfoMessageEvent = nameof(GetModeratorUserInfoMessageEvent);
    public const string GetMOTDMessageEvent = nameof(GetMOTDMessageEvent);
    public const string GetMySanctionStatusMessageEvent = nameof(GetMySanctionStatusMessageEvent);
    public const string GetNextTargetedOfferMessageEvent = nameof(GetNextTargetedOfferMessageEvent);
    public const string GetNftClaimsMessageEvent = nameof(GetNftClaimsMessageEvent);
    public const string GetNftCollectionsMessageEvent = nameof(GetNftCollectionsMessageEvent);
    public const string GetNftCreditsMessageEvent = nameof(GetNftCreditsMessageEvent);
    public const string GetNftStoreOffersMessageEvent = nameof(GetNftStoreOffersMessageEvent);
    public const string GetNftTradeInventoryMessageEvent = nameof(GetNftTradeInventoryMessageEvent);
    public const string GetNftTransferFeeMessageEvent = nameof(GetNftTransferFeeMessageEvent);
    public const string GetNowPlayingMessageEvent = nameof(GetNowPlayingMessageEvent);
    public const string GetOccupiedTilesMessageEvent = nameof(GetOccupiedTilesMessageEvent);
    public const string GetOfficialRoomsMessageEvent = nameof(GetOfficialRoomsMessageEvent);
    public const string GetOfficialSongIdMessageEvent = nameof(GetOfficialSongIdMessageEvent);
    public const string GetPendingCallsForHelpMessageEvent = nameof(
        GetPendingCallsForHelpMessageEvent
    );
    public const string GetPetCommandsMessageEvent = nameof(GetPetCommandsMessageEvent);
    public const string GetPetInfoMessageEvent = nameof(GetPetInfoMessageEvent);
    public const string GetPetInventoryMessageEvent = nameof(GetPetInventoryMessageEvent);
    public const string GetPetRetirementPriceMessageEvent = nameof(
        GetPetRetirementPriceMessageEvent
    );
    public const string GetPopularRoomTagsMessageEvent = nameof(GetPopularRoomTagsMessageEvent);
    public const string GetPrivateMarketplaceOffersReceivedMessageEvent = nameof(
        GetPrivateMarketplaceOffersReceivedMessageEvent
    );
    public const string GetPrivateMarketplaceOffersSentMessageEvent = nameof(
        GetPrivateMarketplaceOffersSentMessageEvent
    );
    public const string GetProductOfferMessageEvent = nameof(GetProductOfferMessageEvent);
    public const string GetPromoArticlesMessageEvent = nameof(GetPromoArticlesMessageEvent);
    public const string GetQuestsMessageEvent = nameof(GetQuestsMessageEvent);
    public const string GetQuizQuestionsMessageEvent = nameof(GetQuizQuestionsMessageEvent);
    public const string GetRaidProtectionSettingsMessageEvent = nameof(
        GetRaidProtectionSettingsMessageEvent
    );
    public const string GetRecyclerPrizesMessageEvent = nameof(GetRecyclerPrizesMessageEvent);
    public const string GetRecyclerStatusMessageEvent = nameof(GetRecyclerStatusMessageEvent);
    public const string GetRelationshipStatusInfoMessageEvent = nameof(
        GetRelationshipStatusInfoMessageEvent
    );
    public const string GetRentOrBuyoutOfferMessageEvent = nameof(GetRentOrBuyoutOfferMessageEvent);
    public const string GetResolutionAchievementsMessageEvent = nameof(
        GetResolutionAchievementsMessageEvent
    );
    public const string GetRoomAdPurchaseInfoMessageEvent = nameof(
        GetRoomAdPurchaseInfoMessageEvent
    );
    public const string GetRoomChatlogMessageEvent = nameof(GetRoomChatlogMessageEvent);
    public const string GetRoomEntryTileMessageEvent = nameof(GetRoomEntryTileMessageEvent);
    public const string GetRoomSettingsMessageEvent = nameof(GetRoomSettingsMessageEvent);
    public const string GetRoomVisitsMessageEvent = nameof(GetRoomVisitsMessageEvent);
    public const string GetSeasonalCalendarDailyMessageEvent = nameof(
        GetSeasonalCalendarDailyMessageEvent
    );
    public const string GetSeasonalQuestsOnlyMessageEvent = nameof(
        GetSeasonalQuestsOnlyMessageEvent
    );
    public const string GetSecondsUntilMessageEvent = nameof(GetSecondsUntilMessageEvent);
    public const string GetSelectedBadgesMessageEvent = nameof(GetSelectedBadgesMessageEvent);
    public const string GetSelectedNftWardrobeOutfitMessageEvent = nameof(
        GetSelectedNftWardrobeOutfitMessageEvent
    );
    public const string GetSellablePetPalettesMessageEvent = nameof(
        GetSellablePetPalettesMessageEvent
    );
    public const string GetSilverMessageEvent = nameof(GetSilverMessageEvent);
    public const string GetSnowWarGameTokensOfferMessageEvent = nameof(
        GetSnowWarGameTokensOfferMessageEvent
    );
    public const string GetSongInfoMessageEvent = nameof(GetSongInfoMessageEvent);
    public const string GetSoundMachinePlayListMessageEvent = nameof(
        GetSoundMachinePlayListMessageEvent
    );
    public const string GetSoundSettingsMessageEvent = nameof(GetSoundSettingsMessageEvent);
    public const string GetTalentTrackMessageEvent = nameof(GetTalentTrackMessageEvent);
    public const string GetTalentTrackLevelMessageEvent = nameof(GetTalentTrackLevelMessageEvent);
    public const string GetThreadMessageEvent = nameof(GetThreadMessageEvent);
    public const string GetThreadsMessageEvent = nameof(GetThreadsMessageEvent);
    public const string GetUnreadForumsCountMessageEvent = nameof(GetUnreadForumsCountMessageEvent);
    public const string GetUserChatlogMessageEvent = nameof(GetUserChatlogMessageEvent);
    public const string GetUserEventCatsMessageEvent = nameof(GetUserEventCatsMessageEvent);
    public const string GetUserFlatCatsMessageEvent = nameof(GetUserFlatCatsMessageEvent);
    public const string GetUserGameAchievementsMessageEvent = nameof(
        GetUserGameAchievementsMessageEvent
    );
    public const string GetUserNftChatStylesMessageEvent = nameof(GetUserNftChatStylesMessageEvent);
    public const string GetUserNftWardrobeMessageEvent = nameof(GetUserNftWardrobeMessageEvent);
    public const string GetUserSongDisksMessageEvent = nameof(GetUserSongDisksMessageEvent);
    public const string GetWardrobeMessageEvent = nameof(GetWardrobeMessageEvent);
    public const string GetWeeklyCompetitiveLeaderboardMessageEvent = nameof(
        GetWeeklyCompetitiveLeaderboardMessageEvent
    );
    public const string GetWeeklyGameRewardMessageEvent = nameof(GetWeeklyGameRewardMessageEvent);
    public const string GetWeeklyGameRewardWinnersMessageEvent = nameof(
        GetWeeklyGameRewardWinnersMessageEvent
    );
    public const string GetYoutubeDisplayStatusMessageEvent = nameof(
        GetYoutubeDisplayStatusMessageEvent
    );
    public const string GiveSupplementToPetMessageEvent = nameof(GiveSupplementToPetMessageEvent);
    public const string GuideAdvertisementReadMessageEvent = nameof(
        GuideAdvertisementReadMessageEvent
    );
    public const string GuideSessionCreateMessageEvent = nameof(GuideSessionCreateMessageEvent);
    public const string GuideSessionFeedbackMessageEvent = nameof(GuideSessionFeedbackMessageEvent);
    public const string GuideSessionGetRequesterRoomMessageEvent = nameof(
        GuideSessionGetRequesterRoomMessageEvent
    );
    public const string GuideSessionGuideDecidesMessageEvent = nameof(
        GuideSessionGuideDecidesMessageEvent
    );
    public const string GuideSessionInviteRequesterMessageEvent = nameof(
        GuideSessionInviteRequesterMessageEvent
    );
    public const string GuideSessionIsTypingMessageEvent = nameof(GuideSessionIsTypingMessageEvent);
    public const string GuideSessionMessageMessageEvent = nameof(GuideSessionMessageMessageEvent);
    public const string GuideSessionOnDutyUpdateMessageEvent = nameof(
        GuideSessionOnDutyUpdateMessageEvent
    );
    public const string GuideSessionReportMessageEvent = nameof(GuideSessionReportMessageEvent);
    public const string GuideSessionRequesterCancelsMessageEvent = nameof(
        GuideSessionRequesterCancelsMessageEvent
    );
    public const string GuideSessionResolvedMessageEvent = nameof(GuideSessionResolvedMessageEvent);
    public const string GuildBaseSearchMessageEvent = nameof(GuildBaseSearchMessageEvent);
    public const string HabboSearchMessageEvent = nameof(HabboSearchMessageEvent);
    public const string HarvestPetMessageEvent = nameof(HarvestPetMessageEvent);
    public const string HasClaimedProductMessageEvent = nameof(HasClaimedProductMessageEvent);
    public const string IgnoreUserMessageEvent = nameof(IgnoreUserMessageEvent);
    public const string IncomeRewardClaimMessageEvent = nameof(IncomeRewardClaimMessageEvent);
    public const string IncomeRewardStatusMessageEvent = nameof(IncomeRewardStatusMessageEvent);
    public const string InfoRetrieveMessageEvent = nameof(InfoRetrieveMessageEvent);
    public const string InitDiffieHandshakeMessageEvent = nameof(InitDiffieHandshakeMessageEvent);
    public const string InterstitialShownMessageEvent = nameof(InterstitialShownMessageEvent);
    public const string InviteFriendToGroupMessageEvent = nameof(InviteFriendToGroupMessageEvent);
    public const string InviteRoomUserToGroupMessageEvent = nameof(
        InviteRoomUserToGroupMessageEvent
    );
    public const string JoinHabboGroupMessageEvent = nameof(JoinHabboGroupMessageEvent);
    public const string KickMemberMessageEvent = nameof(KickMemberMessageEvent);
    public const string KickUserMessageEvent = nameof(KickUserMessageEvent);
    public const string LagWarningReportMessageEvent = nameof(LagWarningReportMessageEvent);
    public const string LatencyPingReportMessageEvent = nameof(LatencyPingReportMessageEvent);
    public const string LatencyPingRequestMessageEvent = nameof(LatencyPingRequestMessageEvent);
    public const string LetUserInMessageEvent = nameof(LetUserInMessageEvent);
    public const string LockAllChestsMessageEvent = nameof(LockAllChestsMessageEvent);
    public const string LookToMessageEvent = nameof(LookToMessageEvent);
    public const string MakeOfferMessageEvent = nameof(MakeOfferMessageEvent);
    public const string MakePrivateMarketplaceOfferMessageEvent = nameof(
        MakePrivateMarketplaceOfferMessageEvent
    );
    public const string MarkCatalogNewAdditionsPageOpenedMessageEvent = nameof(
        MarkCatalogNewAdditionsPageOpenedMessageEvent
    );
    public const string MessengerInitMessageEvent = nameof(MessengerInitMessageEvent);
    public const string MintItemMessageEvent = nameof(MintItemMessageEvent);
    public const string ModAlertMessageEvent = nameof(ModAlertMessageEvent);
    public const string ModBanMessageEvent = nameof(ModBanMessageEvent);
    public const string ModerateMessageMessageEvent = nameof(ModerateMessageMessageEvent);
    public const string ModerateRoomMessageEvent = nameof(ModerateRoomMessageEvent);
    public const string ModerateThreadMessageEvent = nameof(ModerateThreadMessageEvent);
    public const string ModeratorActionMessageEvent = nameof(ModeratorActionMessageEvent);
    public const string ModKickMessageEvent = nameof(ModKickMessageEvent);
    public const string ModMessageMessageEvent = nameof(ModMessageMessageEvent);
    public const string ModMuteMessageEvent = nameof(ModMuteMessageEvent);
    public const string ModToolPreferencesMessageEvent = nameof(ModToolPreferencesMessageEvent);
    public const string ModToolSanctionMessageEvent = nameof(ModToolSanctionMessageEvent);
    public const string ModTradingLockMessageEvent = nameof(ModTradingLockMessageEvent);
    public const string MountPetMessageEvent = nameof(MountPetMessageEvent);
    public const string MoveAvatarMessageEvent = nameof(MoveAvatarMessageEvent);
    public const string MoveEntityInFlatMessageEvent = nameof(MoveEntityInFlatMessageEvent);
    public const string MoveObjectMessageEvent = nameof(MoveObjectMessageEvent);
    public const string MovePetMessageEvent = nameof(MovePetMessageEvent);
    public const string MoveWallItemMessageEvent = nameof(MoveWallItemMessageEvent);
    public const string MuteAllInRoomMessageEvent = nameof(MuteAllInRoomMessageEvent);
    public const string MuteUserMessageEvent = nameof(MuteUserMessageEvent);
    public const string MyFavouriteRoomsSearchMessageEvent = nameof(
        MyFavouriteRoomsSearchMessageEvent
    );
    public const string MyFrequentRoomHistorySearchMessageEvent = nameof(
        MyFrequentRoomHistorySearchMessageEvent
    );
    public const string MyFriendsRoomsSearchMessageEvent = nameof(MyFriendsRoomsSearchMessageEvent);
    public const string MyGuildBasesSearchMessageEvent = nameof(MyGuildBasesSearchMessageEvent);
    public const string MyRecommendedRoomsMessageEvent = nameof(MyRecommendedRoomsMessageEvent);
    public const string MyRoomHistorySearchMessageEvent = nameof(MyRoomHistorySearchMessageEvent);
    public const string MyRoomRightsSearchMessageEvent = nameof(MyRoomRightsSearchMessageEvent);
    public const string MyRoomsSearchMessageEvent = nameof(MyRoomsSearchMessageEvent);
    public const string MysteryBoxWaitingCanceledMessageEvent = nameof(
        MysteryBoxWaitingCanceledMessageEvent
    );
    public const string NavigatorAddCollapsedCategoryMessageEvent = nameof(
        NavigatorAddCollapsedCategoryMessageEvent
    );
    public const string NavigatorAddSavedSearchMessageEvent = nameof(
        NavigatorAddSavedSearchMessageEvent
    );
    public const string NavigatorDeleteSavedSearchMessageEvent = nameof(
        NavigatorDeleteSavedSearchMessageEvent
    );
    public const string NavigatorRemoveCollapsedCategoryMessageEvent = nameof(
        NavigatorRemoveCollapsedCategoryMessageEvent
    );
    public const string NavigatorSetSearchCodeViewModeMessageEvent = nameof(
        NavigatorSetSearchCodeViewModeMessageEvent
    );
    public const string NewNavigatorInitMessageEvent = nameof(NewNavigatorInitMessageEvent);
    public const string NewNavigatorSearchMessageEvent = nameof(NewNavigatorSearchMessageEvent);
    public const string NewUserExperienceGetGiftsMessageEvent = nameof(
        NewUserExperienceGetGiftsMessageEvent
    );
    public const string NewUserExperienceScriptProceedMessageEvent = nameof(
        NewUserExperienceScriptProceedMessageEvent
    );
    public const string NftCollectiblesClaimBonusItemMessageEvent = nameof(
        NftCollectiblesClaimBonusItemMessageEvent
    );
    public const string NftCollectiblesClaimRewardItemMessageEvent = nameof(
        NftCollectiblesClaimRewardItemMessageEvent
    );
    public const string NftStorePurchaseMessageEvent = nameof(NftStorePurchaseMessageEvent);
    public const string NftTransferAssetsMessageEvent = nameof(NftTransferAssetsMessageEvent);
    public const string OpenCampaignCalendarDoorAsStaffMessageEvent = nameof(
        OpenCampaignCalendarDoorAsStaffMessageEvent
    );
    public const string OpenCampaignCalendarDoorMessageEvent = nameof(
        OpenCampaignCalendarDoorMessageEvent
    );
    public const string OpenChestAndGetContentsMessageEvent = nameof(
        OpenChestAndGetContentsMessageEvent
    );
    public const string OpenMessageEvent = nameof(OpenMessageEvent);
    public const string OpenFlatConnectionMessageEvent = nameof(OpenFlatConnectionMessageEvent);
    public const string OpenMysteryTrophyMessageEvent = nameof(OpenMysteryTrophyMessageEvent);
    public const string OpenPetPackageMessageEvent = nameof(OpenPetPackageMessageEvent);
    public const string OpenQuestTrackerMessageEvent = nameof(OpenQuestTrackerMessageEvent);
    public const string OpenTradingMessageEvent = nameof(OpenTradingMessageEvent);
    public const string PassCarryItemMessageEvent = nameof(PassCarryItemMessageEvent);
    public const string PassCarryItemToPetMessageEvent = nameof(PassCarryItemToPetMessageEvent);
    public const string PeerUsersClassificationMessageEvent = nameof(
        PeerUsersClassificationMessageEvent
    );
    public const string PerformanceLogMessageEvent = nameof(PerformanceLogMessageEvent);
    public const string PetSelectedMessageEvent = nameof(PetSelectedMessageEvent);
    public const string PhotoCompetitionMessageEvent = nameof(PhotoCompetitionMessageEvent);
    public const string PickIssuesMessageEvent = nameof(PickIssuesMessageEvent);
    public const string PickUpAllItemsFromRoomMessageEvent = nameof(
        PickUpAllItemsFromRoomMessageEvent
    );
    public const string PickupObjectMessageEvent = nameof(PickupObjectMessageEvent);
    public const string PlaceBotMessageEvent = nameof(PlaceBotMessageEvent);
    public const string PlaceObjectMessageEvent = nameof(PlaceObjectMessageEvent);
    public const string PlacePetMessageEvent = nameof(PlacePetMessageEvent);
    public const string PlacePostItMessageEvent = nameof(PlacePostItMessageEvent);
    public const string PollAnswerMessageEvent = nameof(PollAnswerMessageEvent);
    public const string PollRejectMessageEvent = nameof(PollRejectMessageEvent);
    public const string PollStartMessageEvent = nameof(PollStartMessageEvent);
    public const string PongMessageEvent = nameof(PongMessageEvent);
    public const string PopularRoomsSearchMessageEvent = nameof(PopularRoomsSearchMessageEvent);
    public const string PostMessageMessageEvent = nameof(PostMessageMessageEvent);
    public const string PostQuizAnswersMessageEvent = nameof(PostQuizAnswersMessageEvent);
    public const string PresentOpenMessageEvent = nameof(PresentOpenMessageEvent);
    public const string ProgressTreasureHuntMessageEvent = nameof(ProgressTreasureHuntMessageEvent);
    public const string PublishPhotoMessageEvent = nameof(PublishPhotoMessageEvent);
    public const string PurchaseBasicMembershipExtensionMessageEvent = nameof(
        PurchaseBasicMembershipExtensionMessageEvent
    );
    public const string PurchaseFromCatalogAsGiftMessageEvent = nameof(
        PurchaseFromCatalogAsGiftMessageEvent
    );
    public const string PurchaseFromCatalogMessageEvent = nameof(PurchaseFromCatalogMessageEvent);
    public const string PurchaseMintTokenMessageEvent = nameof(PurchaseMintTokenMessageEvent);
    public const string PurchaseNameChangeMessageEvent = nameof(PurchaseNameChangeMessageEvent);
    public const string PurchasePhotoMessageEvent = nameof(PurchasePhotoMessageEvent);
    public const string PurchaseRewardTrackPremiumMessageEvent = nameof(
        PurchaseRewardTrackPremiumMessageEvent
    );
    public const string PurchaseRoomAdMessageEvent = nameof(PurchaseRoomAdMessageEvent);
    public const string PurchaseSnowWarGameTokensOfferMessageEvent = nameof(
        PurchaseSnowWarGameTokensOfferMessageEvent
    );
    public const string PurchaseTargetedOfferMessageEvent = nameof(
        PurchaseTargetedOfferMessageEvent
    );
    public const string PurchaseVipMembershipExtensionMessageEvent = nameof(
        PurchaseVipMembershipExtensionMessageEvent
    );
    public const string QuitMessageEvent = nameof(QuitMessageEvent);
    public const string RateFlatMessageEvent = nameof(RateFlatMessageEvent);
    public const string RecallAllPrivateMarketplaceOffersMessageEvent = nameof(
        RecallAllPrivateMarketplaceOffersMessageEvent
    );
    public const string RecolorFurnitureMessageEvent = nameof(RecolorFurnitureMessageEvent);
    public const string RecycleItemsMessageEvent = nameof(RecycleItemsMessageEvent);
    public const string RedeemMarketplaceOfferCreditsMessageEvent = nameof(
        RedeemMarketplaceOfferCreditsMessageEvent
    );
    public const string RedeemVoucherMessageEvent = nameof(RedeemVoucherMessageEvent);
    public const string RejectAllGroupInvitationsMessageEvent = nameof(
        RejectAllGroupInvitationsMessageEvent
    );
    public const string RejectMembershipRequestMessageEvent = nameof(
        RejectMembershipRequestMessageEvent
    );
    public const string RejectQuestMessageEvent = nameof(RejectQuestMessageEvent);
    public const string ReleaseIssuesMessageEvent = nameof(ReleaseIssuesMessageEvent);
    public const string ReleaseReservedNameMessageEvent = nameof(ReleaseReservedNameMessageEvent);
    public const string RelinkTeleportMessageEvent = nameof(RelinkTeleportMessageEvent);
    public const string RemoveAdminRightsFromMemberMessageEvent = nameof(
        RemoveAdminRightsFromMemberMessageEvent
    );
    public const string RemoveAllRightsMessageEvent = nameof(RemoveAllRightsMessageEvent);
    public const string RemoveBotFromFlatMessageEvent = nameof(RemoveBotFromFlatMessageEvent);
    public const string RemoveFriendMessageEvent = nameof(RemoveFriendMessageEvent);
    public const string RemoveFromCustomFilterMessageEvent = nameof(
        RemoveFromCustomFilterMessageEvent
    );
    public const string RemoveItemMessageEvent = nameof(RemoveItemMessageEvent);
    public const string RemoveItemFromTradeMessageEvent = nameof(RemoveItemFromTradeMessageEvent);
    public const string RemoveJukeboxDiskMessageEvent = nameof(RemoveJukeboxDiskMessageEvent);
    public const string RemoveNftFromTradeMessageEvent = nameof(RemoveNftFromTradeMessageEvent);
    public const string RemoveOwnRoomRightsRoomMessageEvent = nameof(
        RemoveOwnRoomRightsRoomMessageEvent
    );
    public const string RemovePetFromFlatMessageEvent = nameof(RemovePetFromFlatMessageEvent);
    public const string RemoveRightsMessageEvent = nameof(RemoveRightsMessageEvent);
    public const string RemoveSaddleFromPetMessageEvent = nameof(RemoveSaddleFromPetMessageEvent);
    public const string RenamePetMessageEvent = nameof(RenamePetMessageEvent);
    public const string RenderRoomMessageEvent = nameof(RenderRoomMessageEvent);
    public const string RenderRoomThumbnailMessageEvent = nameof(RenderRoomThumbnailMessageEvent);
    public const string RentableSpaceCancelRentMessageEvent = nameof(
        RentableSpaceCancelRentMessageEvent
    );
    public const string RentableSpaceRentMessageEvent = nameof(RentableSpaceRentMessageEvent);
    public const string RentableSpaceStatusMessageEvent = nameof(RentableSpaceStatusMessageEvent);
    public const string ReplenishRespectMessageEvent = nameof(ReplenishRespectMessageEvent);
    public const string RequestABadgeMessageEvent = nameof(RequestABadgeMessageEvent);
    public const string RequestCameraConfigurationMessageEvent = nameof(
        RequestCameraConfigurationMessageEvent
    );
    public const string RequestFriendMessageEvent = nameof(RequestFriendMessageEvent);
    public const string RequestFurniByRoomMessageEvent = nameof(RequestFurniByRoomMessageEvent);
    public const string RequestFurniInventoryMessageEvent = nameof(
        RequestFurniInventoryMessageEvent
    );
    public const string RequestFurniInventoryWhenNotInRoomMessageEvent = nameof(
        RequestFurniInventoryWhenNotInRoomMessageEvent
    );
    public const string RequestRoomPropertySetMessageEvent = nameof(
        RequestRoomPropertySetMessageEvent
    );
    public const string ResetPhoneNumberStateMessageEvent = nameof(
        ResetPhoneNumberStateMessageEvent
    );
    public const string ResetResolutionAchievementMessageEvent = nameof(
        ResetResolutionAchievementMessageEvent
    );
    public const string ResetUnseenItemIdsMessageEvent = nameof(ResetUnseenItemIdsMessageEvent);
    public const string ResetUnseenItemsMessageEvent = nameof(ResetUnseenItemsMessageEvent);
    public const string RespectPetMessageEvent = nameof(RespectPetMessageEvent);
    public const string RespectUserMessageEvent = nameof(RespectUserMessageEvent);
    public const string RespondGroupInvitationMessageEvent = nameof(
        RespondGroupInvitationMessageEvent
    );
    public const string RetirePetMessageEvent = nameof(RetirePetMessageEvent);
    public const string RoomAdEventTabAdClickedMessageEvent = nameof(
        RoomAdEventTabAdClickedMessageEvent
    );
    public const string RoomAdEventTabViewedMessageEvent = nameof(RoomAdEventTabViewedMessageEvent);
    public const string RoomAdPurchaseInitiatedMessageEvent = nameof(
        RoomAdPurchaseInitiatedMessageEvent
    );
    public const string RoomAdSearchMessageEvent = nameof(RoomAdSearchMessageEvent);
    public const string RoomCompetitionInitMessageEvent = nameof(RoomCompetitionInitMessageEvent);
    public const string RoomDimmerChangeStateMessageEvent = nameof(
        RoomDimmerChangeStateMessageEvent
    );
    public const string RoomDimmerGetPresetsMessageEvent = nameof(RoomDimmerGetPresetsMessageEvent);
    public const string RoomDimmerSavePresetMessageEvent = nameof(RoomDimmerSavePresetMessageEvent);
    public const string RoomNetworkOpenConnectionMessageEvent = nameof(
        RoomNetworkOpenConnectionMessageEvent
    );
    public const string RoomsWhereMyFriendsAreSearchMessageEvent = nameof(
        RoomsWhereMyFriendsAreSearchMessageEvent
    );
    public const string RoomsWithHighestScoreSearchMessageEvent = nameof(
        RoomsWithHighestScoreSearchMessageEvent
    );
    public const string RoomTextSearchMessageEvent = nameof(RoomTextSearchMessageEvent);
    public const string RoomUsersClassificationMessageEvent = nameof(
        RoomUsersClassificationMessageEvent
    );
    public const string SaveRaidProtectionSettingsMessageEvent = nameof(
        SaveRaidProtectionSettingsMessageEvent
    );
    public const string SaveRoomSettingsMessageEvent = nameof(SaveRoomSettingsMessageEvent);
    public const string SaveUserNftWardrobeMessageEvent = nameof(SaveUserNftWardrobeMessageEvent);
    public const string SaveWardrobeOutfitMessageEvent = nameof(SaveWardrobeOutfitMessageEvent);
    public const string ScrGetKickbackInfoMessageEvent = nameof(ScrGetKickbackInfoMessageEvent);
    public const string ScrGetUserInfoMessageEvent = nameof(ScrGetUserInfoMessageEvent);
    public const string SelectClubGiftMessageEvent = nameof(SelectClubGiftMessageEvent);
    public const string SelectFavouriteHabboGroupMessageEvent = nameof(
        SelectFavouriteHabboGroupMessageEvent
    );
    public const string SelectInitialRoomMessageEvent = nameof(SelectInitialRoomMessageEvent);
    public const string SelfDonateItemMessageEvent = nameof(SelfDonateItemMessageEvent);
    public const string SendHabbiconMessageEvent = nameof(SendHabbiconMessageEvent);
    public const string SendMsgMessageEvent = nameof(SendMsgMessageEvent);
    public const string SendRoomInviteMessageEvent = nameof(SendRoomInviteMessageEvent);
    public const string SetActivatedBadgesMessageEvent = nameof(SetActivatedBadgesMessageEvent);
    public const string SetAdjacentCustomStackingHeightMessageEvent = nameof(
        SetAdjacentCustomStackingHeightMessageEvent
    );
    public const string SetAreaHideDataMessageEvent = nameof(SetAreaHideDataMessageEvent);
    public const string SetChatPreferencesMessageEvent = nameof(SetChatPreferencesMessageEvent);
    public const string SetChatStylePreferenceMessageEvent = nameof(
        SetChatStylePreferenceMessageEvent
    );
    public const string SetChestNotificationPreferencesMessageEvent = nameof(
        SetChestNotificationPreferencesMessageEvent
    );
    public const string SetChestOptionsMessageEvent = nameof(SetChestOptionsMessageEvent);
    public const string SetChestPreferencesMessageEvent = nameof(SetChestPreferencesMessageEvent);
    public const string SetClothingChangeDataMessageEvent = nameof(
        SetClothingChangeDataMessageEvent
    );
    public const string SetCustomStackingHeightMessageEvent = nameof(
        SetCustomStackingHeightMessageEvent
    );
    public const string GetWiredUiEditorMessageEvent = nameof(GetWiredUiEditorMessageEvent);
    public const string SaveWiredUiMessageEvent = nameof(SaveWiredUiMessageEvent);
    public const string WiredUiInputMessageEvent = nameof(WiredUiInputMessageEvent);
    public const string SkipWiredCinematicMessageEvent = nameof(SkipWiredCinematicMessageEvent);
    public const string WiredCinematicSpeechDoneMessageEvent = nameof(
        WiredCinematicSpeechDoneMessageEvent
    );
    public const string WiredContextMenuSelectMessageEvent = nameof(
        WiredContextMenuSelectMessageEvent
    );
    public const string SetFurnitureLabelDataMessageEvent = nameof(
        SetFurnitureLabelDataMessageEvent
    );
    public const string SetFurnitureLabelSettingsMessageEvent = nameof(
        SetFurnitureLabelSettingsMessageEvent
    );
    public const string SetFurnitureRegionDataMessageEvent = nameof(
        SetFurnitureRegionDataMessageEvent
    );
    public const string SetGroupInvitationModeMessageEvent = nameof(
        SetGroupInvitationModeMessageEvent
    );
    public const string SetKeyboardLayoutMessageEvent = nameof(SetKeyboardLayoutMessageEvent);
    public const string SynchronizeSharedAddonsMessageEvent = nameof(
        SynchronizeSharedAddonsMessageEvent
    );
    public const string SetDiscordPreferencesMessageEvent = nameof(
        SetDiscordPreferencesMessageEvent
    );
    public const string SetIgnoreRoomInvitesMessageEvent = nameof(SetIgnoreRoomInvitesMessageEvent);
    public const string SetItemDataMessageEvent = nameof(SetItemDataMessageEvent);
    public const string SetMannequinFigureMessageEvent = nameof(SetMannequinFigureMessageEvent);
    public const string SetMannequinNameMessageEvent = nameof(SetMannequinNameMessageEvent);
    public const string SetNewNavigatorWindowPreferencesMessageEvent = nameof(
        SetNewNavigatorWindowPreferencesMessageEvent
    );
    public const string SetObjectDataMessageEvent = nameof(SetObjectDataMessageEvent);
    public const string SetOnlineIndicatorPreferenceMessageEvent = nameof(
        SetOnlineIndicatorPreferenceMessageEvent
    );
    public const string SetPhoneNumberVerificationStatusMessageEvent = nameof(
        SetPhoneNumberVerificationStatusMessageEvent
    );
    public const string SetRandomStateMessageEvent = nameof(SetRandomStateMessageEvent);
    public const string SetRelationshipStatusMessageEvent = nameof(
        SetRelationshipStatusMessageEvent
    );
    public const string SetRoomBackgroundColorDataMessageEvent = nameof(
        SetRoomBackgroundColorDataMessageEvent
    );
    public const string SetRoomCameraPreferencesMessageEvent = nameof(
        SetRoomCameraPreferencesMessageEvent
    );
    public const string SetRoomSessionTagsMessageEvent = nameof(SetRoomSessionTagsMessageEvent);
    public const string SetSoundSettingsMessageEvent = nameof(SetSoundSettingsMessageEvent);
    public const string SetTargetedOfferStateMessageEvent = nameof(
        SetTargetedOfferStateMessageEvent
    );
    public const string SetUIFlagsMessageEvent = nameof(SetUIFlagsMessageEvent);
    public const string SetYoutubeDisplayPlaylistMessageEvent = nameof(
        SetYoutubeDisplayPlaylistMessageEvent
    );
    public const string ShopTargetedOfferViewedMessageEvent = nameof(
        ShopTargetedOfferViewedMessageEvent
    );
    public const string ShoutMessageEvent = nameof(ShoutMessageEvent);
    public const string SignMessageEvent = nameof(SignMessageEvent);
    public const string SilverFeeMessageEvent = nameof(SilverFeeMessageEvent);
    public const string SpinWheelOfFortuneMessageEvent = nameof(SpinWheelOfFortuneMessageEvent);
    public const string SSOTicketMessageEvent = nameof(SSOTicketMessageEvent);
    public const string StartAddingToChestMessageEvent = nameof(StartAddingToChestMessageEvent);
    public const string StartCampaignMessageEvent = nameof(StartCampaignMessageEvent);
    public const string StartTypingMessageEvent = nameof(StartTypingMessageEvent);
    public const string SubmitRoomToCompetitionMessageEvent = nameof(
        SubmitRoomToCompetitionMessageEvent
    );
    public const string SwitchAvatarMessageEvent = nameof(SwitchAvatarMessageEvent);
    public const string ThrowDiceMessageEvent = nameof(ThrowDiceMessageEvent);
    public const string TogglePetBreedingPermissionMessageEvent = nameof(
        TogglePetBreedingPermissionMessageEvent
    );
    public const string TogglePetRidingPermissionMessageEvent = nameof(
        TogglePetRidingPermissionMessageEvent
    );
    public const string ToggleStaffPickMessageEvent = nameof(ToggleStaffPickMessageEvent);
    public const string TriggerHabbiconMessageEvent = nameof(TriggerHabbiconMessageEvent);
    public const string TryPhoneNumberMessageEvent = nameof(TryPhoneNumberMessageEvent);
    public const string TurnToMessageEvent = nameof(TurnToMessageEvent);
    public const string UnacceptTradingMessageEvent = nameof(UnacceptTradingMessageEvent);
    public const string UnbanUserFromRoomMessageEvent = nameof(UnbanUserFromRoomMessageEvent);
    public const string UnblockGroupMemberMessageEvent = nameof(UnblockGroupMemberMessageEvent);
    public const string UnblockUserMessageEvent = nameof(UnblockUserMessageEvent);
    public const string UnfavoriteHabbiconMessageEvent = nameof(UnfavoriteHabbiconMessageEvent);
    public const string UnignoreUserMessageEvent = nameof(UnignoreUserMessageEvent);
    public const string UniqueIDMessageEvent = nameof(UniqueIDMessageEvent);
    public const string UnknownOutgoing_129MessageEvent = nameof(UnknownOutgoing_129MessageEvent);
    public const string UnknownOutgoing_41HMessageEvent = nameof(UnknownOutgoing_41HMessageEvent);
    public const string UnknownOutgoing_423MessageEvent = nameof(UnknownOutgoing_423MessageEvent);
    public const string UnknownOutgoing_4mMessageEvent = nameof(UnknownOutgoing_4mMessageEvent);
    public const string UnknownOutgoing_51LMessageEvent = nameof(UnknownOutgoing_51LMessageEvent);
    public const string UnknownOutgoing_92yMessageEvent = nameof(UnknownOutgoing_92yMessageEvent);
    public const string UnknownOutgoing_cFMessageEvent = nameof(UnknownOutgoing_cFMessageEvent);
    public const string UnknownOutgoing_cLMessageEvent = nameof(UnknownOutgoing_cLMessageEvent);
    public const string UnknownOutgoing_HMMessageEvent = nameof(UnknownOutgoing_HMMessageEvent);
    public const string UnknownOutgoing_I1OMessageEvent = nameof(UnknownOutgoing_I1OMessageEvent);
    public const string UnknownOutgoing_K2HMessageEvent = nameof(UnknownOutgoing_K2HMessageEvent);
    public const string UnknownOutgoing_S1aMessageEvent = nameof(UnknownOutgoing_S1aMessageEvent);
    public const string UnknownOutgoing_S8MessageEvent = nameof(UnknownOutgoing_S8MessageEvent);
    public const string UnknownOutgoing_v1TMessageEvent = nameof(UnknownOutgoing_v1TMessageEvent);
    public const string UnknownOutgoing_vmMessageEvent = nameof(UnknownOutgoing_vmMessageEvent);
    public const string UnknownOutgoing_wEMessageEvent = nameof(UnknownOutgoing_wEMessageEvent);
    public const string UnknownOutgoing_Y1EMessageEvent = nameof(UnknownOutgoing_Y1EMessageEvent);
    public const string UnmuteUserMessageEvent = nameof(UnmuteUserMessageEvent);
    public const string UpdateActionMessageEvent = nameof(UpdateActionMessageEvent);
    public const string UpdateAddonMessageEvent = nameof(UpdateAddonMessageEvent);
    public const string UpdateConditionMessageEvent = nameof(UpdateConditionMessageEvent);
    public const string UpdateFigureDataMessageEvent = nameof(UpdateFigureDataMessageEvent);
    public const string UpdateFloorPropertiesMessageEvent = nameof(
        UpdateFloorPropertiesMessageEvent
    );
    public const string UpdateForumReadMarkerMessageEvent = nameof(
        UpdateForumReadMarkerMessageEvent
    );
    public const string UpdateForumSettingsMessageEvent = nameof(UpdateForumSettingsMessageEvent);
    public const string UpdateGuildBadgeMessageEvent = nameof(UpdateGuildBadgeMessageEvent);
    public const string UpdateGuildColorsMessageEvent = nameof(UpdateGuildColorsMessageEvent);
    public const string UpdateGuildIdentityMessageEvent = nameof(UpdateGuildIdentityMessageEvent);
    public const string UpdateGuildSettingsMessageEvent = nameof(UpdateGuildSettingsMessageEvent);
    public const string UpdateHomeRoomMessageEvent = nameof(UpdateHomeRoomMessageEvent);
    public const string UpdateRoomCategoryAndTradeSettingsMessageEvent = nameof(
        UpdateRoomCategoryAndTradeSettingsMessageEvent
    );
    public const string UpdateRoomFilterMessageEvent = nameof(UpdateRoomFilterMessageEvent);
    public const string UpdateSelectorMessageEvent = nameof(UpdateSelectorMessageEvent);
    public const string UpdateThreadMessageEvent = nameof(UpdateThreadMessageEvent);
    public const string UpdateTriggerMessageEvent = nameof(UpdateTriggerMessageEvent);
    public const string UpdateVariableMessageEvent = nameof(UpdateVariableMessageEvent);
    public const string UpgradeChestMessageEvent = nameof(UpgradeChestMessageEvent);
    public const string UseFurnitureMessageEvent = nameof(UseFurnitureMessageEvent);
    public const string UseWallItemMessageEvent = nameof(UseWallItemMessageEvent);
    public const string VerifyCodeMessageEvent = nameof(VerifyCodeMessageEvent);
    public const string VersionCheckMessageEvent = nameof(VersionCheckMessageEvent);
    public const string VisitUserMessageEvent = nameof(VisitUserMessageEvent);
    public const string VariableLeaderboardReplaceSubscriptionMessageEvent = nameof(
        VariableLeaderboardReplaceSubscriptionMessageEvent
    );
    public const string VoteForRoomMessageEvent = nameof(VoteForRoomMessageEvent);
    public const string WhisperMessageEvent = nameof(WhisperMessageEvent);
    public const string WiredClearErrorLogsMessageEvent = nameof(WiredClearErrorLogsMessageEvent);
    public const string WiredClickUserMessageEvent = nameof(WiredClickUserMessageEvent);
    public const string WiredDeleteAllVariableHoldersMessageEvent = nameof(
        WiredDeleteAllVariableHoldersMessageEvent
    );
    public const string WiredGenerateWebApiKeyMessageEvent = nameof(
        WiredGenerateWebApiKeyMessageEvent
    );
    public const string WiredGetAllVariableHoldersMessageEvent = nameof(
        WiredGetAllVariableHoldersMessageEvent
    );
    public const string WiredGetAllVariablesDiffsMessageEvent = nameof(
        WiredGetAllVariablesDiffsMessageEvent
    );
    public const string WiredGetAllVariablesHashMessageEvent = nameof(
        WiredGetAllVariablesHashMessageEvent
    );
    public const string WiredGetErrorLogsMessageEvent = nameof(WiredGetErrorLogsMessageEvent);
    public const string WiredGetRoomLogsMessageEvent = nameof(WiredGetRoomLogsMessageEvent);
    public const string WiredGetRoomSettingsMessageEvent = nameof(WiredGetRoomSettingsMessageEvent);
    public const string WiredGetRoomStatsMessageEvent = nameof(WiredGetRoomStatsMessageEvent);
    public const string WiredGetUserPermanentVariablesMessageEvent = nameof(
        WiredGetUserPermanentVariablesMessageEvent
    );
    public const string WiredGetVariableOwnersPageMessageEvent = nameof(
        WiredGetVariableOwnersPageMessageEvent
    );
    public const string WiredGetVariablesForObjectMessageEvent = nameof(
        WiredGetVariablesForObjectMessageEvent
    );
    public const string WiredLinkCreateNetworkMessageEvent = nameof(
        WiredLinkCreateNetworkMessageEvent
    );
    public const string WiredLinkDeleteNetworkMessageEvent = nameof(
        WiredLinkDeleteNetworkMessageEvent
    );
    public const string WiredLinkGetConfigurationMessageEvent = nameof(
        WiredLinkGetConfigurationMessageEvent
    );
    public const string WiredLinkGetConnectionsMessageEvent = nameof(
        WiredLinkGetConnectionsMessageEvent
    );
    public const string WiredLinkRenameNetworkMessageEvent = nameof(
        WiredLinkRenameNetworkMessageEvent
    );
    public const string WiredLinkSaveConfigurationMessageEvent = nameof(
        WiredLinkSaveConfigurationMessageEvent
    );
    public const string WiredOpenContractMessageEvent = nameof(WiredOpenContractMessageEvent);
    public const string WiredSetObjectVariableValueMessageEvent = nameof(
        WiredSetObjectVariableValueMessageEvent
    );
    public const string WiredSetPreferencesMessageEvent = nameof(WiredSetPreferencesMessageEvent);
    public const string WiredSetRoomSettingsMessageEvent = nameof(WiredSetRoomSettingsMessageEvent);
    public const string WiredSetUserPermanentVariableMessageEvent = nameof(
        WiredSetUserPermanentVariableMessageEvent
    );
    public const string WiredTradeAddDeleteItemsMessageEvent = nameof(
        WiredTradeAddDeleteItemsMessageEvent
    );
    public const string WiredTradeCancelMessageEvent = nameof(WiredTradeCancelMessageEvent);
    public const string WiredTradeConfirmMessageEvent = nameof(WiredTradeConfirmMessageEvent);
    public const string WiredTransactionGetChestLogsMessageEvent = nameof(
        WiredTransactionGetChestLogsMessageEvent
    );
    public const string WiredTransactionGetLogDetailsMessageEvent = nameof(
        WiredTransactionGetLogDetailsMessageEvent
    );
    public const string WiredTransactionGetRoomLogsMessageEvent = nameof(
        WiredTransactionGetRoomLogsMessageEvent
    );
    public const string WiredUpdateContractMessageEvent = nameof(WiredUpdateContractMessageEvent);
    public const string WiredUpdateRoomMessageEvent = nameof(WiredUpdateRoomMessageEvent);
    public const string WithdrawAllFromChestMessageEvent = nameof(WithdrawAllFromChestMessageEvent);
    public const string WithdrawCoinsFromChestMessageEvent = nameof(
        WithdrawCoinsFromChestMessageEvent
    );
    public const string WithdrawCreditVaultMessageEvent = nameof(WithdrawCreditVaultMessageEvent);
    public const string WithdrawItemsFromChestMessageEvent = nameof(
        WithdrawItemsFromChestMessageEvent
    );
    #endregion

    // Turbo's own extensions, not Habbo's. Only a client that asks sends or receives them; see
    // docs/client-capabilities.md.
    #region Turbo
    public const string TurboClientCapabilitiesMessageEvent = nameof(
        TurboClientCapabilitiesMessageEvent
    );
    public const string TurboCommandSuggestMessageEvent = nameof(TurboCommandSuggestMessageEvent);
    public const string TurboStarterRoomPictureMessageEvent = nameof(
        TurboStarterRoomPictureMessageEvent
    );
    public const string TurboWebSessionRequestMessageEvent = nameof(
        TurboWebSessionRequestMessageEvent
    );
    public const string TurboClientExtensionReportMessageEvent = nameof(
        TurboClientExtensionReportMessageEvent
    );
    #endregion
}

/// <summary>Every packet the server writes, by name; see <see cref="MessageEvent"/>.</summary>
internal static class MessageComposer
{
    #region Outgoing
    public const string AcceptFriendResultMessageComposer = nameof(
        AcceptFriendResultMessageComposer
    );
    public const string AccountPreferencesMessageComposer = nameof(
        AccountPreferencesMessageComposer
    );
    public const string AccountSafetyLockStatusChangeMessageComposer = nameof(
        AccountSafetyLockStatusChangeMessageComposer
    );
    public const string AchievementMessageComposer = nameof(AchievementMessageComposer);
    public const string AchievementResolutionCompletedMessageComposer = nameof(
        AchievementResolutionCompletedMessageComposer
    );
    public const string AchievementResolutionProgressMessageComposer = nameof(
        AchievementResolutionProgressMessageComposer
    );
    public const string AchievementResolutionsMessageComposer = nameof(
        AchievementResolutionsMessageComposer
    );
    public const string AchievementsMessageComposer = nameof(AchievementsMessageComposer);
    public const string AchievementsScoreMessageComposer = nameof(AchievementsScoreMessageComposer);
    public const string ActivityPointsMessageComposer = nameof(ActivityPointsMessageComposer);
    public const string ApproveNameMessageComposer = nameof(ApproveNameMessageComposer);
    public const string AreaHideMessageComposer = nameof(AreaHideMessageComposer);
    public const string AuthenticationOKMessageComposer = nameof(AuthenticationOKMessageComposer);
    public const string AvailabilityStatusMessageComposer = nameof(
        AvailabilityStatusMessageComposer
    );
    public const string AvatarEffectActivatedMessageComposer = nameof(
        AvatarEffectActivatedMessageComposer
    );
    public const string AvatarEffectAddedMessageComposer = nameof(AvatarEffectAddedMessageComposer);
    public const string AvatarEffectExpiredMessageComposer = nameof(
        AvatarEffectExpiredMessageComposer
    );
    public const string AvatarEffectMessageComposer = nameof(AvatarEffectMessageComposer);
    public const string AvatarEffectSelectedMessageComposer = nameof(
        AvatarEffectSelectedMessageComposer
    );
    public const string AvatarEffectsMessageComposer = nameof(AvatarEffectsMessageComposer);
    public const string AvatarListMessageComposer = nameof(AvatarListMessageComposer);
    public const string AvatarManagementStateMessageComposer = nameof(
        AvatarManagementStateMessageComposer
    );
    public const string BadgeInfoMessageComposer = nameof(BadgeInfoMessageComposer);
    public const string BadgeLeaderboardResultMessageComposer = nameof(
        BadgeLeaderboardResultMessageComposer
    );
    public const string BadgePointLimitsMessageComposer = nameof(BadgePointLimitsMessageComposer);
    public const string BadgeReceivedMessageComposer = nameof(BadgeReceivedMessageComposer);
    public const string BadgesMessageComposer = nameof(BadgesMessageComposer);
    public const string BanInfoMessageComposer = nameof(BanInfoMessageComposer);
    public const string BannedUsersFromRoomMessageComposer = nameof(
        BannedUsersFromRoomMessageComposer
    );
    public const string BlockListMessageComposer = nameof(BlockListMessageComposer);
    public const string BlockUserUpdateMessageComposer = nameof(BlockUserUpdateMessageComposer);
    public const string BonusRareInfoMessageComposer = nameof(BonusRareInfoMessageComposer);
    public const string BotAddedToInventoryMessageComposer = nameof(
        BotAddedToInventoryMessageComposer
    );
    public const string BotCommandConfigurationMessageComposer = nameof(
        BotCommandConfigurationMessageComposer
    );
    public const string BotErrorMessageComposer = nameof(BotErrorMessageComposer);
    public const string BotForceOpenContextMenuMessageComposer = nameof(
        BotForceOpenContextMenuMessageComposer
    );
    public const string BotInventoryMessageComposer = nameof(BotInventoryMessageComposer);
    public const string BotRemovedFromInventoryMessageComposer = nameof(
        BotRemovedFromInventoryMessageComposer
    );
    public const string BotSkillListUpdateMessageComposer = nameof(
        BotSkillListUpdateMessageComposer
    );
    public const string BuildersClubFurniCountMessageComposer = nameof(
        BuildersClubFurniCountMessageComposer
    );
    public const string BuildersClubPlacementWarningMessageComposer = nameof(
        BuildersClubPlacementWarningMessageComposer
    );
    public const string BuildersClubSubscriptionStatusMessageComposer = nameof(
        BuildersClubSubscriptionStatusMessageComposer
    );
    public const string BundleDiscountRulesetMessageComposer = nameof(
        BundleDiscountRulesetMessageComposer
    );
    public const string CallForHelpDisabledNotifyMessageComposer = nameof(
        CallForHelpDisabledNotifyMessageComposer
    );
    public const string CallForHelpPendingCallsDeletedMessageComposer = nameof(
        CallForHelpPendingCallsDeletedMessageComposer
    );
    public const string CallForHelpPendingCallsMessageComposer = nameof(
        CallForHelpPendingCallsMessageComposer
    );
    public const string CallForHelpReplyMessageComposer = nameof(CallForHelpReplyMessageComposer);
    public const string CallForHelpResultMessageComposer = nameof(CallForHelpResultMessageComposer);
    public const string CameraPublishStatusMessageComposer = nameof(
        CameraPublishStatusMessageComposer
    );
    public const string CameraPurchaseOKMessageComposer = nameof(CameraPurchaseOKMessageComposer);
    public const string CameraStorageUrlMessageComposer = nameof(CameraStorageUrlMessageComposer);
    public const string CampaignCalendarDataMessageComposer = nameof(
        CampaignCalendarDataMessageComposer
    );
    public const string CampaignCalendarDoorOpenedMessageComposer = nameof(
        CampaignCalendarDoorOpenedMessageComposer
    );
    public const string CancelMysteryBoxWaitMessageComposer = nameof(
        CancelMysteryBoxWaitMessageComposer
    );
    public const string CanCreateRoomEventMessageComposer = nameof(
        CanCreateRoomEventMessageComposer
    );
    public const string CanCreateRoomMessageComposer = nameof(CanCreateRoomMessageComposer);
    public const string CantConnectMessageComposer = nameof(CantConnectMessageComposer);
    public const string CarryObjectMessageComposer = nameof(CarryObjectMessageComposer);
    public const string CatalogIndexMessageComposer = nameof(CatalogIndexMessageComposer);
    public const string CatalogPageMessageComposer = nameof(CatalogPageMessageComposer);
    public const string CatalogPageWithEarliestExpiryMessageComposer = nameof(
        CatalogPageWithEarliestExpiryMessageComposer
    );
    public const string CatalogPublishedMessageComposer = nameof(CatalogPublishedMessageComposer);
    public const string CategoriesWithVisitorCountMessageComposer = nameof(
        CategoriesWithVisitorCountMessageComposer
    );
    public const string CfhChatlogMessageComposer = nameof(CfhChatlogMessageComposer);
    public const string CfhSanctionMessageComposer = nameof(CfhSanctionMessageComposer);
    public const string CfhTopicsInitMessageComposer = nameof(CfhTopicsInitMessageComposer);
    public const string ChangeEmailResultMessageComposer = nameof(ChangeEmailResultMessageComposer);
    public const string ChangeUserNameResultMessageComposer = nameof(
        ChangeUserNameResultMessageComposer
    );
    public const string ChatMessageComposer = nameof(ChatMessageComposer);
    public const string ChatReviewSessionDetachedMessageComposer = nameof(
        ChatReviewSessionDetachedMessageComposer
    );
    public const string ChatReviewSessionOfferedToGuideMessageComposer = nameof(
        ChatReviewSessionOfferedToGuideMessageComposer
    );
    public const string ChatReviewSessionResultsMessageComposer = nameof(
        ChatReviewSessionResultsMessageComposer
    );
    public const string ChatReviewSessionStartedMessageComposer = nameof(
        ChatReviewSessionStartedMessageComposer
    );
    public const string ChatReviewSessionVotingStatusMessageComposer = nameof(
        ChatReviewSessionVotingStatusMessageComposer
    );
    public const string CheckUserNameResultMessageComposer = nameof(
        CheckUserNameResultMessageComposer
    );
    public const string ChestPreferencesUpdateSuccessMessageComposer = nameof(
        ChestPreferencesUpdateSuccessMessageComposer
    );
    public const string CitizenshipVipOfferPromoEnabledMessageComposer = nameof(
        CitizenshipVipOfferPromoEnabledMessageComposer
    );
    public const string ClaimProductResultMessageComposer = nameof(
        ClaimProductResultMessageComposer
    );
    public const string CloseConnectionMessageComposer = nameof(CloseConnectionMessageComposer);
    public const string ClubGiftInfoMessageComposer = nameof(ClubGiftInfoMessageComposer);
    public const string ClubGiftNotificationMessageComposer = nameof(
        ClubGiftNotificationMessageComposer
    );
    public const string ClubGiftSelectedMessageComposer = nameof(ClubGiftSelectedMessageComposer);
    public const string CoinsChestContentsMessageComposer = nameof(
        CoinsChestContentsMessageComposer
    );
    public const string CollectableMintableItemTypesMessageComposer = nameof(
        CollectableMintableItemTypesMessageComposer
    );
    public const string CollectibleMintableItemResultMessageComposer = nameof(
        CollectibleMintableItemResultMessageComposer
    );
    public const string CollectibleMintingEnabledMessageComposer = nameof(
        CollectibleMintingEnabledMessageComposer
    );
    public const string CollectibleMintTokenCountMessageComposer = nameof(
        CollectibleMintTokenCountMessageComposer
    );
    public const string CollectibleMintTokenOffersMessageComposer = nameof(
        CollectibleMintTokenOffersMessageComposer
    );
    public const string CollectibleWalletAddressesMessageComposer = nameof(
        CollectibleWalletAddressesMessageComposer
    );
    public const string CommunityGoalHallOfFameMessageComposer = nameof(
        CommunityGoalHallOfFameMessageComposer
    );
    public const string CommunityGoalProgressMessageComposer = nameof(
        CommunityGoalProgressMessageComposer
    );
    public const string CommunityVoteReceivedMessageComposer = nameof(
        CommunityVoteReceivedMessageComposer
    );
    public const string CompetitionEntrySubmitResultMessageComposer = nameof(
        CompetitionEntrySubmitResultMessageComposer
    );
    public const string CompetitionRoomsDataMessageComposer = nameof(
        CompetitionRoomsDataMessageComposer
    );
    public const string CompetitionStatusMessageComposer = nameof(CompetitionStatusMessageComposer);
    public const string CompetitionVotingInfoMessageComposer = nameof(
        CompetitionVotingInfoMessageComposer
    );
    public const string CompleteDiffieHandshakeMessageComposer = nameof(
        CompleteDiffieHandshakeMessageComposer
    );
    public const string ConcurrentUsersGoalProgressMessageComposer = nameof(
        ConcurrentUsersGoalProgressMessageComposer
    );
    public const string ConfigurationItemStatesMessageComposer = nameof(
        ConfigurationItemStatesMessageComposer
    );
    public const string ConfirmBreedingRequestMessageComposer = nameof(
        ConfirmBreedingRequestMessageComposer
    );
    public const string ConfirmBreedingResultMessageComposer = nameof(
        ConfirmBreedingResultMessageComposer
    );
    public const string ConsoleMessageHistoryMessageComposer = nameof(
        ConsoleMessageHistoryMessageComposer
    );
    public const string ConvertedRoomIdMessageComposer = nameof(ConvertedRoomIdMessageComposer);
    public const string CraftableProductsMessageComposer = nameof(CraftableProductsMessageComposer);
    public const string CraftingRecipeMessageComposer = nameof(CraftingRecipeMessageComposer);
    public const string CraftingRecipesAvailableMessageComposer = nameof(
        CraftingRecipesAvailableMessageComposer
    );
    public const string CraftingResultMessageComposer = nameof(CraftingResultMessageComposer);
    public const string CreateAvatarResultMessageComposer = nameof(
        CreateAvatarResultMessageComposer
    );
    public const string CreditBalanceMessageComposer = nameof(CreditBalanceMessageComposer);
    public const string CreditVaultStatusMessageComposer = nameof(CreditVaultStatusMessageComposer);
    public const string CurrentTimingCodeMessageComposer = nameof(CurrentTimingCodeMessageComposer);
    public const string CustomUserNotificationMessageComposer = nameof(
        CustomUserNotificationMessageComposer
    );
    public const string DailyTasksActiveListMessageComposer = nameof(
        DailyTasksActiveListMessageComposer
    );
    public const string DailyTasksTasksAddedMessageComposer = nameof(
        DailyTasksTasksAddedMessageComposer
    );
    public const string DailyTasksTaskUpdateMessageComposer = nameof(
        DailyTasksTaskUpdateMessageComposer
    );
    public const string DanceMessageComposer = nameof(DanceMessageComposer);
    public const string DiceValueMessageComposer = nameof(DiceValueMessageComposer);
    public const string DisconnectReasonMessageComposer = nameof(DisconnectReasonMessageComposer);
    public const string DiscordPreferencesMessageComposer = nameof(
        DiscordPreferencesMessageComposer
    );
    public const string DoorbellMessageComposer = nameof(DoorbellMessageComposer);
    public const string ElementPointerMessageComposer = nameof(ElementPointerMessageComposer);
    public const string EmailStatusResultMessageComposer = nameof(EmailStatusResultMessageComposer);
    public const string EmeraldBalanceMessageComposer = nameof(EmeraldBalanceMessageComposer);
    public const string EpicPopupMessageComposer = nameof(EpicPopupMessageComposer);
    public const string ErrorReportMessageComposer = nameof(ErrorReportMessageComposer);
    public const string ExpressionMessageComposer = nameof(ExpressionMessageComposer);
    public const string ExtendedProfileChangedMessageComposer = nameof(
        ExtendedProfileChangedMessageComposer
    );
    public const string ExtendedProfileMessageComposer = nameof(ExtendedProfileMessageComposer);
    public const string FavoriteMembershipUpdateMessageComposer = nameof(
        FavoriteMembershipUpdateMessageComposer
    );
    public const string FavouriteChangedMessageComposer = nameof(FavouriteChangedMessageComposer);
    public const string FavouritesMessageComposer = nameof(FavouritesMessageComposer);
    public const string FigureSetIdsMessageComposer = nameof(FigureSetIdsMessageComposer);
    public const string FigureUpdateMessageComposer = nameof(FigureUpdateMessageComposer);
    public const string FindFriendsProcessResultMessageComposer = nameof(
        FindFriendsProcessResultMessageComposer
    );
    public const string FlatAccessDeniedMessageComposer = nameof(FlatAccessDeniedMessageComposer);
    public const string FlatAccessibleMessageComposer = nameof(FlatAccessibleMessageComposer);
    public const string FlatControllerAddedMessageComposer = nameof(
        FlatControllerAddedMessageComposer
    );
    public const string FlatControllerRemovedMessageComposer = nameof(
        FlatControllerRemovedMessageComposer
    );
    public const string FlatControllersMessageComposer = nameof(FlatControllersMessageComposer);
    public const string FlatCreatedMessageComposer = nameof(FlatCreatedMessageComposer);
    public const string FloodControlMessageComposer = nameof(FloodControlMessageComposer);
    public const string FloorHeightMapMessageComposer = nameof(FloorHeightMapMessageComposer);
    public const string FollowFriendFailedMessageComposer = nameof(
        FollowFriendFailedMessageComposer
    );
    public const string ForumDataMessageComposer = nameof(ForumDataMessageComposer);
    public const string ForumsListMessageComposer = nameof(ForumsListMessageComposer);
    public const string ForumThreadsMessageComposer = nameof(ForumThreadsMessageComposer);
    public const string FriendFurniCancelLockMessageComposer = nameof(
        FriendFurniCancelLockMessageComposer
    );
    public const string FriendFurniOtherLockConfirmedMessageComposer = nameof(
        FriendFurniOtherLockConfirmedMessageComposer
    );
    public const string FriendFurniStartConfirmationMessageComposer = nameof(
        FriendFurniStartConfirmationMessageComposer
    );
    public const string FriendListFragmentMessageComposer = nameof(
        FriendListFragmentMessageComposer
    );
    public const string FriendListUpdateMessageComposer = nameof(FriendListUpdateMessageComposer);
    public const string FriendNotificationMessageComposer = nameof(
        FriendNotificationMessageComposer
    );
    public const string FriendRequestsMessageComposer = nameof(FriendRequestsMessageComposer);
    public const string FurniByRoomInventoryMessageComposer = nameof(
        FurniByRoomInventoryMessageComposer
    );
    public const string FurniListAddOrUpdateMessageComposer = nameof(
        FurniListAddOrUpdateMessageComposer
    );
    public const string FurniListInvalidateMessageComposer = nameof(
        FurniListInvalidateMessageComposer
    );
    public const string FurniListMessageComposer = nameof(FurniListMessageComposer);
    public const string FurniListRemoveMessageComposer = nameof(FurniListRemoveMessageComposer);
    public const string FurniListRemoveMultipleMessageComposer = nameof(
        FurniListRemoveMultipleMessageComposer
    );
    public const string FurniRecolorUpdateMessageComposer = nameof(
        FurniRecolorUpdateMessageComposer
    );
    public const string FurniRentOrBuyoutOfferMessageComposer = nameof(
        FurniRentOrBuyoutOfferMessageComposer
    );
    public const string FurnitureAliasesMessageComposer = nameof(FurnitureAliasesMessageComposer);
    public const string WiredUiEditorOpenMessageComposer = nameof(WiredUiEditorOpenMessageComposer);
    public const string WiredUiEditorMessageComposer = nameof(WiredUiEditorMessageComposer);
    public const string WiredUiSaveResultMessageComposer = nameof(WiredUiSaveResultMessageComposer);
    public const string WiredUiShowMessageComposer = nameof(WiredUiShowMessageComposer);
    public const string WiredUiHideMessageComposer = nameof(WiredUiHideMessageComposer);
    public const string WiredUiInputResultMessageComposer = nameof(
        WiredUiInputResultMessageComposer
    );
    public const string WiredCinematicMessageComposer = nameof(WiredCinematicMessageComposer);
    public const string WiredPlaySampleMessageComposer = nameof(WiredPlaySampleMessageComposer);
    public const string WiredFurniContextMenuMessageComposer = nameof(
        WiredFurniContextMenuMessageComposer
    );
    public const string FurnitureLabelsAndRegionsMessageComposer = nameof(
        FurnitureLabelsAndRegionsMessageComposer
    );
    public const string FurnitureLabelsAndRegionsUpdateMessageComposer = nameof(
        FurnitureLabelsAndRegionsUpdateMessageComposer
    );
    public const string Game2AccountGameStatusMessageComposer = nameof(
        Game2AccountGameStatusMessageComposer
    );
    public const string Game2ArenaEnteredMessageComposer = nameof(Game2ArenaEnteredMessageComposer);
    public const string Game2EnterArenaFailedMessageComposer = nameof(
        Game2EnterArenaFailedMessageComposer
    );
    public const string Game2EnterArenaMessageComposer = nameof(Game2EnterArenaMessageComposer);
    public const string Game2FriendsLeaderboardMessageComposer = nameof(
        Game2FriendsLeaderboardMessageComposer
    );
    public const string Game2FullGameStatusMessageComposer = nameof(
        Game2FullGameStatusMessageComposer
    );
    public const string Game2GameCancelledMessageComposer = nameof(
        Game2GameCancelledMessageComposer
    );
    public const string Game2GameChatFromPlayerMessageComposer = nameof(
        Game2GameChatFromPlayerMessageComposer
    );
    public const string Game2GameCreatedMessageComposer = nameof(Game2GameCreatedMessageComposer);
    public const string Game2GameDirectoryStatusMessageComposer = nameof(
        Game2GameDirectoryStatusMessageComposer
    );
    public const string Game2GameEndingMessageComposer = nameof(Game2GameEndingMessageComposer);
    public const string Game2GameLongDataMessageComposer = nameof(Game2GameLongDataMessageComposer);
    public const string Game2GameNotFoundMessageComposer = nameof(Game2GameNotFoundMessageComposer);
    public const string Game2GameRejoinMessageComposer = nameof(Game2GameRejoinMessageComposer);
    public const string Game2GameStartedMessageComposer = nameof(Game2GameStartedMessageComposer);
    public const string Game2GameStatusMessageComposer = nameof(Game2GameStatusMessageComposer);
    public const string Game2InArenaQueueMessageComposer = nameof(Game2InArenaQueueMessageComposer);
    public const string Game2JoiningGameFailedMessageComposer = nameof(
        Game2JoiningGameFailedMessageComposer
    );
    public const string Game2PlayerExitedGameArenaMessageComposer = nameof(
        Game2PlayerExitedGameArenaMessageComposer
    );
    public const string Game2PlayerRematchesMessageComposer = nameof(
        Game2PlayerRematchesMessageComposer
    );
    public const string Game2StageEndingMessageComposer = nameof(Game2StageEndingMessageComposer);
    public const string Game2StageLoadMessageComposer = nameof(Game2StageLoadMessageComposer);
    public const string Game2StageRunningMessageComposer = nameof(Game2StageRunningMessageComposer);
    public const string Game2StageStartingMessageComposer = nameof(
        Game2StageStartingMessageComposer
    );
    public const string Game2StageStillLoadingMessageComposer = nameof(
        Game2StageStillLoadingMessageComposer
    );
    public const string Game2StartCounterMessageComposer = nameof(Game2StartCounterMessageComposer);
    public const string Game2StartingGameFailedMessageComposer = nameof(
        Game2StartingGameFailedMessageComposer
    );
    public const string Game2StopCounterMessageComposer = nameof(Game2StopCounterMessageComposer);
    public const string Game2TotalGroupLeaderboardMessageComposer = nameof(
        Game2TotalGroupLeaderboardMessageComposer
    );
    public const string Game2TotalLeaderboardMessageComposer = nameof(
        Game2TotalLeaderboardMessageComposer
    );
    public const string Game2UserBlockedMessageComposer = nameof(Game2UserBlockedMessageComposer);
    public const string Game2UserJoinedGameMessageComposer = nameof(
        Game2UserJoinedGameMessageComposer
    );
    public const string Game2UserLeftGameMessageComposer = nameof(Game2UserLeftGameMessageComposer);
    public const string Game2WeeklyFriendsLeaderboardMessageComposer = nameof(
        Game2WeeklyFriendsLeaderboardMessageComposer
    );
    public const string Game2WeeklyGroupLeaderboardMessageComposer = nameof(
        Game2WeeklyGroupLeaderboardMessageComposer
    );
    public const string Game2WeeklyLeaderboardMessageComposer = nameof(
        Game2WeeklyLeaderboardMessageComposer
    );
    public const string GamePlayerValueMessageComposer = nameof(GamePlayerValueMessageComposer);
    public const string GenericErrorMessageComposer = nameof(GenericErrorMessageComposer);
    public const string GetCustomFilterResultMessageComposer = nameof(
        GetCustomFilterResultMessageComposer
    );
    public const string GetGuestRoomResultMessageComposer = nameof(
        GetGuestRoomResultMessageComposer
    );
    public const string GiftReceiverNotFoundMessageComposer = nameof(
        GiftReceiverNotFoundMessageComposer
    );
    public const string GiftWrappingConfigurationMessageComposer = nameof(
        GiftWrappingConfigurationMessageComposer
    );
    public const string GotMysteryBoxPrizeMessageComposer = nameof(
        GotMysteryBoxPrizeMessageComposer
    );
    public const string GoToBreedingNestFailureMessageComposer = nameof(
        GoToBreedingNestFailureMessageComposer
    );
    public const string GroupDetailsChangedMessageComposer = nameof(
        GroupDetailsChangedMessageComposer
    );
    public const string GroupInvitationActionResultMessageComposer = nameof(
        GroupInvitationActionResultMessageComposer
    );
    public const string GroupInvitationCountMessageComposer = nameof(
        GroupInvitationCountMessageComposer
    );
    public const string GroupInvitationModeMessageComposer = nameof(
        GroupInvitationModeMessageComposer
    );
    public const string GroupInvitationUpdateMessageComposer = nameof(
        GroupInvitationUpdateMessageComposer
    );
    public const string GroupInviteResultMessageComposer = nameof(GroupInviteResultMessageComposer);
    public const string GroupMembershipRequestedMessageComposer = nameof(
        GroupMembershipRequestedMessageComposer
    );
    public const string GroupsOverviewMessageComposer = nameof(GroupsOverviewMessageComposer);
    public const string GuestRoomSearchResultMessageComposer = nameof(
        GuestRoomSearchResultMessageComposer
    );
    public const string GuideOnDutyStatusMessageComposer = nameof(GuideOnDutyStatusMessageComposer);
    public const string GuideReportingStatusMessageComposer = nameof(
        GuideReportingStatusMessageComposer
    );
    public const string GuideSessionAttachedMessageComposer = nameof(
        GuideSessionAttachedMessageComposer
    );
    public const string GuideSessionDetachedMessageComposer = nameof(
        GuideSessionDetachedMessageComposer
    );
    public const string GuideSessionEndedMessageComposer = nameof(GuideSessionEndedMessageComposer);
    public const string GuideSessionErrorMessageComposer = nameof(GuideSessionErrorMessageComposer);
    public const string GuideSessionInvitedToGuideRoomMessageComposer = nameof(
        GuideSessionInvitedToGuideRoomMessageComposer
    );
    public const string GuideSessionMessageComposer = nameof(GuideSessionMessageComposer);
    public const string GuideSessionPartnerIsTypingMessageComposer = nameof(
        GuideSessionPartnerIsTypingMessageComposer
    );
    public const string GuideSessionRequesterRoomMessageComposer = nameof(
        GuideSessionRequesterRoomMessageComposer
    );
    public const string GuideSessionStartedMessageComposer = nameof(
        GuideSessionStartedMessageComposer
    );
    public const string GuideTicketCreationResultMessageComposer = nameof(
        GuideTicketCreationResultMessageComposer
    );
    public const string GuideTicketResolutionMessageComposer = nameof(
        GuideTicketResolutionMessageComposer
    );
    public const string GuildCreatedMessageComposer = nameof(GuildCreatedMessageComposer);
    public const string GuildCreationInfoMessageComposer = nameof(GuildCreationInfoMessageComposer);
    public const string GuildEditFailedMessageComposer = nameof(GuildEditFailedMessageComposer);
    public const string GuildEditInfoMessageComposer = nameof(GuildEditInfoMessageComposer);
    public const string GuildEditorDataMessageComposer = nameof(GuildEditorDataMessageComposer);
    public const string GuildFurniContextMenuInfoMessageComposer = nameof(
        GuildFurniContextMenuInfoMessageComposer
    );
    public const string GuildMemberFurniCountInHQMessageComposer = nameof(
        GuildMemberFurniCountInHQMessageComposer
    );
    public const string GuildMemberMgmtFailedMessageComposer = nameof(
        GuildMemberMgmtFailedMessageComposer
    );
    public const string GuildMembershipRejectedMessageComposer = nameof(
        GuildMembershipRejectedMessageComposer
    );
    public const string GuildMembershipsMessageComposer = nameof(GuildMembershipsMessageComposer);
    public const string GuildMembershipUpdatedMessageComposer = nameof(
        GuildMembershipUpdatedMessageComposer
    );
    public const string GuildMembersMessageComposer = nameof(GuildMembersMessageComposer);
    public const string HabbiconInfoMessageComposer = nameof(HabbiconInfoMessageComposer);
    public const string HabbiconShopDataMessageComposer = nameof(HabbiconShopDataMessageComposer);
    public const string HabboAchievementNotificationMessageComposer = nameof(
        HabboAchievementNotificationMessageComposer
    );
    public const string HabboActivityPointNotificationMessageComposer = nameof(
        HabboActivityPointNotificationMessageComposer
    );
    public const string HabboBroadcastMessageComposer = nameof(HabboBroadcastMessageComposer);
    public const string HabboClubExtendOfferMessageComposer = nameof(
        HabboClubExtendOfferMessageComposer
    );
    public const string HabboClubOffersMessageComposer = nameof(HabboClubOffersMessageComposer);
    public const string HabboGroupBadgesMessageComposer = nameof(HabboGroupBadgesMessageComposer);
    public const string HabboGroupDeactivatedMessageComposer = nameof(
        HabboGroupDeactivatedMessageComposer
    );
    public const string HabboGroupDetailsMessageComposer = nameof(HabboGroupDetailsMessageComposer);
    public const string HabboGroupJoinFailedMessageComposer = nameof(
        HabboGroupJoinFailedMessageComposer
    );
    public const string HabboSearchResultMessageComposer = nameof(HabboSearchResultMessageComposer);
    public const string HabboUserBadgesMessageComposer = nameof(HabboUserBadgesMessageComposer);
    public const string HandItemReceivedMessageComposer = nameof(HandItemReceivedMessageComposer);
    public const string HasClaimedProductResponseMessageComposer = nameof(
        HasClaimedProductResponseMessageComposer
    );
    public const string HeightMapMessageComposer = nameof(HeightMapMessageComposer);
    public const string HeightMapUpdateMessageComposer = nameof(HeightMapUpdateMessageComposer);
    public const string HotLooksMessageComposer = nameof(HotLooksMessageComposer);
    public const string IdentityAccountsMessageComposer = nameof(IdentityAccountsMessageComposer);
    public const string IgnoredUsersMessageComposer = nameof(IgnoredUsersMessageComposer);
    public const string IgnoreResultMessageComposer = nameof(IgnoreResultMessageComposer);
    public const string InClientLinkMessageComposer = nameof(InClientLinkMessageComposer);
    public const string IncomeRewardClaimResponseMessageComposer = nameof(
        IncomeRewardClaimResponseMessageComposer
    );
    public const string IncomeRewardNotificationMessageComposer = nameof(
        IncomeRewardNotificationMessageComposer
    );
    public const string IncomeRewardStatusMessageComposer = nameof(
        IncomeRewardStatusMessageComposer
    );
    public const string InfoFeedEnableMessageComposer = nameof(InfoFeedEnableMessageComposer);
    public const string InfoHotelClosedMessageComposer = nameof(InfoHotelClosedMessageComposer);
    public const string InfoHotelClosingMessageComposer = nameof(InfoHotelClosingMessageComposer);
    public const string InitCameraMessageComposer = nameof(InitCameraMessageComposer);
    public const string InitDiffieHandshakeMessageComposer = nameof(
        InitDiffieHandshakeMessageComposer
    );
    public const string InstantMessageErrorMessageComposer = nameof(
        InstantMessageErrorMessageComposer
    );
    public const string InterstitialMessageComposer = nameof(InterstitialMessageComposer);
    public const string IsBadgeRequestFulfilledMessageComposer = nameof(
        IsBadgeRequestFulfilledMessageComposer
    );
    public const string IsFirstLoginOfDayMessageComposer = nameof(IsFirstLoginOfDayMessageComposer);
    public const string IsOfferGiftableMessageComposer = nameof(IsOfferGiftableMessageComposer);
    public const string IssueCloseNotificationMessageComposer = nameof(
        IssueCloseNotificationMessageComposer
    );
    public const string IssueDeletedMessageComposer = nameof(IssueDeletedMessageComposer);
    public const string IssueInfoMessageComposer = nameof(IssueInfoMessageComposer);
    public const string IssuePickFailedMessageComposer = nameof(IssuePickFailedMessageComposer);
    public const string IsUserPartOfCompetitionMessageComposer = nameof(
        IsUserPartOfCompetitionMessageComposer
    );
    public const string ItemAddMessageComposer = nameof(ItemAddMessageComposer);
    public const string ItemDataUpdateMessageComposer = nameof(ItemDataUpdateMessageComposer);
    public const string ItemRemoveMessageComposer = nameof(ItemRemoveMessageComposer);
    public const string ItemRemoveMultipleMessageComposer = nameof(
        ItemRemoveMultipleMessageComposer
    );
    public const string ItemsChestContentsChunkMessageComposer = nameof(
        ItemsChestContentsChunkMessageComposer
    );
    public const string ItemsChestContentsUpdatedMessageComposer = nameof(
        ItemsChestContentsUpdatedMessageComposer
    );
    public const string ItemsMessageComposer = nameof(ItemsMessageComposer);
    public const string ItemsStateUpdateMessageComposer = nameof(ItemsStateUpdateMessageComposer);
    public const string ItemStateUpdateMessageComposer = nameof(ItemStateUpdateMessageComposer);
    public const string ItemUpdateMessageComposer = nameof(ItemUpdateMessageComposer);
    public const string JukeboxPlayListFullMessageComposer = nameof(
        JukeboxPlayListFullMessageComposer
    );
    public const string JukeboxSongDisksMessageComposer = nameof(JukeboxSongDisksMessageComposer);
    public const string LatencyPingResponseMessageComposer = nameof(
        LatencyPingResponseMessageComposer
    );
    public const string LimitedEditionSoldOutMessageComposer = nameof(
        LimitedEditionSoldOutMessageComposer
    );
    public const string LimitedOfferAppearingNextMessageComposer = nameof(
        LimitedOfferAppearingNextMessageComposer
    );
    public const string LoginFailedHotelClosedMessageComposer = nameof(
        LoginFailedHotelClosedMessageComposer
    );
    public const string LtdRaffleEnteredMessageComposer = nameof(LtdRaffleEnteredMessageComposer);
    public const string LtdRaffleResultMessageComposer = nameof(LtdRaffleResultMessageComposer);
    public const string MaintenanceStatusMessageComposer = nameof(MaintenanceStatusMessageComposer);
    public const string MarketplaceBuyOfferResultMessageComposer = nameof(
        MarketplaceBuyOfferResultMessageComposer
    );
    public const string MarketplaceCancelAllOffersResultMessageComposer = nameof(
        MarketplaceCancelAllOffersResultMessageComposer
    );
    public const string MarketplaceCancelOfferResultMessageComposer = nameof(
        MarketplaceCancelOfferResultMessageComposer
    );
    public const string MarketplaceCanMakeOfferResultMessageComposer = nameof(
        MarketplaceCanMakeOfferResultMessageComposer
    );
    public const string MarketplaceClearOwnHistoryResultMessageComposer = nameof(
        MarketplaceClearOwnHistoryResultMessageComposer
    );
    public const string MarketplaceConfigurationMessageComposer = nameof(
        MarketplaceConfigurationMessageComposer
    );
    public const string MarketplaceItemStatsMessageComposer = nameof(
        MarketplaceItemStatsMessageComposer
    );
    public const string MarketplaceMakeOfferResultMessageComposer = nameof(
        MarketplaceMakeOfferResultMessageComposer
    );
    public const string MarketPlaceOffersMessageComposer = nameof(MarketPlaceOffersMessageComposer);
    public const string MarketPlaceOwnOffersMessageComposer = nameof(
        MarketPlaceOwnOffersMessageComposer
    );
    public const string MessengerErrorMessageComposer = nameof(MessengerErrorMessageComposer);
    public const string MessengerInitMessageComposer = nameof(MessengerInitMessageComposer);
    public const string MiniMailNewMessageComposer = nameof(MiniMailNewMessageComposer);
    public const string MiniMailUnreadCountMessageComposer = nameof(
        MiniMailUnreadCountMessageComposer
    );
    public const string ModeratorActionResultMessageComposer = nameof(
        ModeratorActionResultMessageComposer
    );
    public const string ModeratorCautionMessageComposer = nameof(ModeratorCautionMessageComposer);
    public const string ModeratorInitMessageComposer = nameof(ModeratorInitMessageComposer);
    public const string ModeratorMessageComposer = nameof(ModeratorMessageComposer);
    public const string ModeratorRoomInfoMessageComposer = nameof(ModeratorRoomInfoMessageComposer);
    public const string ModeratorToolPreferencesMessageComposer = nameof(
        ModeratorToolPreferencesMessageComposer
    );
    public const string ModeratorUserInfoMessageComposer = nameof(ModeratorUserInfoMessageComposer);
    public const string ModifyCustomFilterResultMessageComposer = nameof(
        ModifyCustomFilterResultMessageComposer
    );
    public const string MOTDNotificationMessageComposer = nameof(MOTDNotificationMessageComposer);
    public const string MuteAllInRoomMessageComposer = nameof(MuteAllInRoomMessageComposer);
    public const string MyCfhReportStatusMessageComposer = nameof(MyCfhReportStatusMessageComposer);
    public const string MysteryBoxKeysMessageComposer = nameof(MysteryBoxKeysMessageComposer);
    public const string NavigatorCollapsedCategoriesMessageComposer = nameof(
        NavigatorCollapsedCategoriesMessageComposer
    );
    public const string NavigatorLiftedRoomsMessageComposer = nameof(
        NavigatorLiftedRoomsMessageComposer
    );
    public const string NavigatorMetaDataMessageComposer = nameof(NavigatorMetaDataMessageComposer);
    public const string NavigatorSavedSearchesMessageComposer = nameof(
        NavigatorSavedSearchesMessageComposer
    );
    public const string NavigatorSearchResultBlocksMessageComposer = nameof(
        NavigatorSearchResultBlocksMessageComposer
    );
    public const string NavigatorSettingsMessageComposer = nameof(NavigatorSettingsMessageComposer);
    public const string NestBreedingSuccessMessageComposer = nameof(
        NestBreedingSuccessMessageComposer
    );
    public const string NewConsoleMessageComposer = nameof(NewConsoleMessageComposer);
    public const string NewFriendRequestMessageComposer = nameof(NewFriendRequestMessageComposer);
    public const string NewNavigatorPreferencesMessageComposer = nameof(
        NewNavigatorPreferencesMessageComposer
    );
    public const string NewUserExperienceGiftOfferMessageComposer = nameof(
        NewUserExperienceGiftOfferMessageComposer
    );
    public const string NewUserExperienceNotCompleteMessageComposer = nameof(
        NewUserExperienceNotCompleteMessageComposer
    );
    public const string NftBonusItemClaimResultMessageComposer = nameof(
        NftBonusItemClaimResultMessageComposer
    );
    public const string NftClaimResultMessageComposer = nameof(NftClaimResultMessageComposer);
    public const string NftClaimsMessageComposer = nameof(NftClaimsMessageComposer);
    public const string NftCollectionsMessageComposer = nameof(NftCollectionsMessageComposer);
    public const string NftCollectionsScoreMessageComposer = nameof(
        NftCollectionsScoreMessageComposer
    );
    public const string NftEmeraldConvertResultMessageComposer = nameof(
        NftEmeraldConvertResultMessageComposer
    );
    public const string NftRewardItemClaimResultMessageComposer = nameof(
        NftRewardItemClaimResultMessageComposer
    );
    public const string NftStoreOffersMessageComposer = nameof(NftStoreOffersMessageComposer);
    public const string NftStorePurchaseMessageComposer = nameof(NftStorePurchaseMessageComposer);
    public const string NftTransferAssetsResultMessageComposer = nameof(
        NftTransferAssetsResultMessageComposer
    );
    public const string NftTransferFeeMessageComposer = nameof(NftTransferFeeMessageComposer);
    public const string NoobnessLevelMessageComposer = nameof(NoobnessLevelMessageComposer);
    public const string NoOwnedRoomsAlertMessageComposer = nameof(NoOwnedRoomsAlertMessageComposer);
    public const string NoSuchFlatMessageComposer = nameof(NoSuchFlatMessageComposer);
    public const string NotEnoughBalanceMessageComposer = nameof(NotEnoughBalanceMessageComposer);
    public const string NotificationDialogMessageComposer = nameof(
        NotificationDialogMessageComposer
    );
    public const string NowPlayingMessageComposer = nameof(NowPlayingMessageComposer);
    public const string ObjectAddMessageComposer = nameof(ObjectAddMessageComposer);
    public const string ObjectDataUpdateMessageComposer = nameof(ObjectDataUpdateMessageComposer);
    public const string ObjectRemoveConfirmMessageComposer = nameof(
        ObjectRemoveConfirmMessageComposer
    );
    public const string ObjectRemoveMessageComposer = nameof(ObjectRemoveMessageComposer);
    public const string ObjectRemoveMultipleMessageComposer = nameof(
        ObjectRemoveMultipleMessageComposer
    );
    public const string ObjectsDataUpdateMessageComposer = nameof(ObjectsDataUpdateMessageComposer);
    public const string ObjectsMessageComposer = nameof(ObjectsMessageComposer);
    public const string ObjectUpdateMessageComposer = nameof(ObjectUpdateMessageComposer);
    public const string OfferRewardDeliveredMessageComposer = nameof(
        OfferRewardDeliveredMessageComposer
    );
    public const string OfficialRoomsMessageComposer = nameof(OfficialRoomsMessageComposer);
    public const string OfficialSongIdMessageComposer = nameof(OfficialSongIdMessageComposer);
    public const string OneWayDoorStatusMessageComposer = nameof(OneWayDoorStatusMessageComposer);
    public const string OpenChestMessageComposer = nameof(OpenChestMessageComposer);
    public const string OpenConnectionMessageComposer = nameof(OpenConnectionMessageComposer);
    public const string OpenMessageComposer = nameof(OpenMessageComposer);
    public const string OpenPetPackageRequestedMessageComposer = nameof(
        OpenPetPackageRequestedMessageComposer
    );
    public const string OpenPetPackageResultMessageComposer = nameof(
        OpenPetPackageResultMessageComposer
    );
    public const string PaidNameChangeOfferMessageComposer = nameof(
        PaidNameChangeOfferMessageComposer
    );
    public const string PaidNameChangeResultMessageComposer = nameof(
        PaidNameChangeResultMessageComposer
    );
    public const string PerkAllowancesMessageComposer = nameof(PerkAllowancesMessageComposer);
    public const string PetAddedToInventoryMessageComposer = nameof(
        PetAddedToInventoryMessageComposer
    );
    public const string PetBreedingMessageComposer = nameof(PetBreedingMessageComposer);
    public const string PetBreedingResultMessageComposer = nameof(PetBreedingResultMessageComposer);
    public const string PetCommandsMessageComposer = nameof(PetCommandsMessageComposer);
    public const string PetExperienceMessageComposer = nameof(PetExperienceMessageComposer);
    public const string PetFigureUpdateMessageComposer = nameof(PetFigureUpdateMessageComposer);
    public const string PetInfoMessageComposer = nameof(PetInfoMessageComposer);
    public const string PetInventoryMessageComposer = nameof(PetInventoryMessageComposer);
    public const string PetLevelNotificationMessageComposer = nameof(
        PetLevelNotificationMessageComposer
    );
    public const string PetLevelUpdateMessageComposer = nameof(PetLevelUpdateMessageComposer);
    public const string PetPlacingErrorMessageComposer = nameof(PetPlacingErrorMessageComposer);
    public const string PetReceivedMessageComposer = nameof(PetReceivedMessageComposer);
    public const string PetRemovedFromInventoryMessageComposer = nameof(
        PetRemovedFromInventoryMessageComposer
    );
    public const string PetRenameResultMessageComposer = nameof(PetRenameResultMessageComposer);
    public const string PetRespectFailedMessageComposer = nameof(PetRespectFailedMessageComposer);
    public const string PetRespectNotificationMessageComposer = nameof(
        PetRespectNotificationMessageComposer
    );
    public const string PetRetirementPriceMessageComposer = nameof(
        PetRetirementPriceMessageComposer
    );
    public const string PetRetirementResultMessageComposer = nameof(
        PetRetirementResultMessageComposer
    );
    public const string PetStatusUpdateMessageComposer = nameof(PetStatusUpdateMessageComposer);
    public const string PetSupplementedNotificationMessageComposer = nameof(
        PetSupplementedNotificationMessageComposer
    );
    public const string PhoneCollectionStateMessageComposer = nameof(
        PhoneCollectionStateMessageComposer
    );
    public const string PickUpAllItemsFromRoomResultMessageComposer = nameof(
        PickUpAllItemsFromRoomResultMessageComposer
    );
    public const string PingMessageComposer = nameof(PingMessageComposer);
    public const string PlayListMessageComposer = nameof(PlayListMessageComposer);
    public const string PlayListSongAddedMessageComposer = nameof(PlayListSongAddedMessageComposer);
    public const string PollContentsMessageComposer = nameof(PollContentsMessageComposer);
    public const string PollErrorMessageComposer = nameof(PollErrorMessageComposer);
    public const string PollOfferMessageComposer = nameof(PollOfferMessageComposer);
    public const string PopularRoomTagsResultMessageComposer = nameof(
        PopularRoomTagsResultMessageComposer
    );
    public const string PostItPlacedMessageComposer = nameof(PostItPlacedMessageComposer);
    public const string PostMessageComposer = nameof(PostMessageComposer);
    public const string PostThreadMessageComposer = nameof(PostThreadMessageComposer);
    public const string PresentOpenedMessageComposer = nameof(PresentOpenedMessageComposer);
    public const string PrivateMarketplaceBuyResultMessageComposer = nameof(
        PrivateMarketplaceBuyResultMessageComposer
    );
    public const string PrivateMarketplaceCancelResultMessageComposer = nameof(
        PrivateMarketplaceCancelResultMessageComposer
    );
    public const string PrivateMarketplaceMakeOfferResultMessageComposer = nameof(
        PrivateMarketplaceMakeOfferResultMessageComposer
    );
    public const string PrivateMarketplaceOffersReceivedMessageComposer = nameof(
        PrivateMarketplaceOffersReceivedMessageComposer
    );
    public const string PrivateMarketplaceOffersSentMessageComposer = nameof(
        PrivateMarketplaceOffersSentMessageComposer
    );
    public const string ProductOfferMessageComposer = nameof(ProductOfferMessageComposer);
    public const string PromoArticlesMessageComposer = nameof(PromoArticlesMessageComposer);
    public const string PurchaseErrorMessageComposer = nameof(PurchaseErrorMessageComposer);
    public const string PurchaseNotAllowedMessageComposer = nameof(
        PurchaseNotAllowedMessageComposer
    );
    public const string PurchaseOKMessageComposer = nameof(PurchaseOKMessageComposer);
    public const string QuestCancelledMessageComposer = nameof(QuestCancelledMessageComposer);
    public const string QuestCompletedMessageComposer = nameof(QuestCompletedMessageComposer);
    public const string QuestDailyMessageComposer = nameof(QuestDailyMessageComposer);
    public const string QuestionAnsweredMessageComposer = nameof(QuestionAnsweredMessageComposer);
    public const string QuestionFinishedMessageComposer = nameof(QuestionFinishedMessageComposer);
    public const string QuestionMessageComposer = nameof(QuestionMessageComposer);
    public const string QuestMessageComposer = nameof(QuestMessageComposer);
    public const string QuestsMessageComposer = nameof(QuestsMessageComposer);
    public const string QuizDataMessageComposer = nameof(QuizDataMessageComposer);
    public const string QuizResultsMessageComposer = nameof(QuizResultsMessageComposer);
    public const string RaidProtectionCapabilityMessageComposer = nameof(
        RaidProtectionCapabilityMessageComposer
    );
    public const string RaidProtectionSettingsMessageComposer = nameof(
        RaidProtectionSettingsMessageComposer
    );
    public const string RaidProtectionSettingsResultMessageComposer = nameof(
        RaidProtectionSettingsResultMessageComposer
    );
    public const string RecyclerFinishedMessageComposer = nameof(RecyclerFinishedMessageComposer);
    public const string RecyclerPrizesMessageComposer = nameof(RecyclerPrizesMessageComposer);
    public const string RecyclerStatusMessageComposer = nameof(RecyclerStatusMessageComposer);
    public const string RedeemNftLootBoxResultMessageComposer = nameof(
        RedeemNftLootBoxResultMessageComposer
    );
    public const string RedeemNftLootBoxStateMessageComposer = nameof(
        RedeemNftLootBoxStateMessageComposer
    );
    public const string RelationshipStatusInfoMessageComposer = nameof(
        RelationshipStatusInfoMessageComposer
    );
    public const string RemainingMutePeriodMessageComposer = nameof(
        RemainingMutePeriodMessageComposer
    );
    public const string RentableSpaceRentFailedMessageComposer = nameof(
        RentableSpaceRentFailedMessageComposer
    );
    public const string RentableSpaceRentOkMessageComposer = nameof(
        RentableSpaceRentOkMessageComposer
    );
    public const string RentableSpaceStatusMessageComposer = nameof(
        RentableSpaceStatusMessageComposer
    );
    public const string RequestSpamWallPostItMessageComposer = nameof(
        RequestSpamWallPostItMessageComposer
    );
    public const string ReservedNamesMessageComposer = nameof(ReservedNamesMessageComposer);
    public const string RespectNotificationMessageComposer = nameof(
        RespectNotificationMessageComposer
    );
    public const string RestoreClientMessageComposer = nameof(RestoreClientMessageComposer);
    public const string RewardTrackClaimResultMessageComposer = nameof(
        RewardTrackClaimResultMessageComposer
    );
    public const string RewardTrackPremiumPurchaseResultMessageComposer = nameof(
        RewardTrackPremiumPurchaseResultMessageComposer
    );
    public const string RewardTrackProgressMessageComposer = nameof(
        RewardTrackProgressMessageComposer
    );
    public const string RewardTracksMessageComposer = nameof(RewardTracksMessageComposer);
    public const string RoomAdErrorMessageComposer = nameof(RoomAdErrorMessageComposer);
    public const string RoomAdPurchaseInfoMessageComposer = nameof(
        RoomAdPurchaseInfoMessageComposer
    );
    public const string RoomChatlogMessageComposer = nameof(RoomChatlogMessageComposer);
    public const string RoomChatSettingsMessageComposer = nameof(RoomChatSettingsMessageComposer);
    public const string RoomDimmerPresetsMessageComposer = nameof(RoomDimmerPresetsMessageComposer);
    public const string RoomEntryInfoMessageComposer = nameof(RoomEntryInfoMessageComposer);
    public const string RoomEntryTileMessageComposer = nameof(RoomEntryTileMessageComposer);
    public const string RoomEventCancelMessageComposer = nameof(RoomEventCancelMessageComposer);
    public const string RoomEventMessageComposer = nameof(RoomEventMessageComposer);
    public const string RoomFilterSettingsMessageComposer = nameof(
        RoomFilterSettingsMessageComposer
    );
    public const string RoomForwardMessageComposer = nameof(RoomForwardMessageComposer);
    public const string RoomInfoUpdatedMessageComposer = nameof(RoomInfoUpdatedMessageComposer);
    public const string RoomInviteErrorMessageComposer = nameof(RoomInviteErrorMessageComposer);
    public const string RoomInviteMessageComposer = nameof(RoomInviteMessageComposer);
    public const string RoomMessageNotificationMessageComposer = nameof(
        RoomMessageNotificationMessageComposer
    );
    public const string RoomOccupiedTilesMessageComposer = nameof(RoomOccupiedTilesMessageComposer);
    public const string RoomPropertyMessageComposer = nameof(RoomPropertyMessageComposer);
    public const string RoomQueueStatusMessageComposer = nameof(RoomQueueStatusMessageComposer);
    public const string RoomRatingMessageComposer = nameof(RoomRatingMessageComposer);
    public const string RoomReadyMessageComposer = nameof(RoomReadyMessageComposer);
    public const string RoomSettingsDataMessageComposer = nameof(RoomSettingsDataMessageComposer);
    public const string RoomSettingsErrorMessageComposer = nameof(RoomSettingsErrorMessageComposer);
    public const string RoomSettingsSavedMessageComposer = nameof(RoomSettingsSavedMessageComposer);
    public const string RoomSettingsSaveErrorMessageComposer = nameof(
        RoomSettingsSaveErrorMessageComposer
    );
    public const string RoomUseHabbiconMessageComposer = nameof(RoomUseHabbiconMessageComposer);
    public const string RoomVisitsMessageComposer = nameof(RoomVisitsMessageComposer);
    public const string RoomVisualizationSettingsMessageComposer = nameof(
        RoomVisualizationSettingsMessageComposer
    );
    public const string SanctionStatusMessageComposer = nameof(SanctionStatusMessageComposer);
    public const string ScrSendKickbackInfoMessageComposer = nameof(
        ScrSendKickbackInfoMessageComposer
    );
    public const string ScrSendUserInfoMessageComposer = nameof(ScrSendUserInfoMessageComposer);
    public const string SeasonalCalendarDailyOfferMessageComposer = nameof(
        SeasonalCalendarDailyOfferMessageComposer
    );
    public const string SeasonalQuestsMessageComposer = nameof(SeasonalQuestsMessageComposer);
    public const string SecondsUntilMessageComposer = nameof(SecondsUntilMessageComposer);
    public const string SelectInitialRoomMessageComposer = nameof(SelectInitialRoomMessageComposer);
    public const string SelfDonationResultMessageComposer = nameof(
        SelfDonationResultMessageComposer
    );
    public const string SellablePetPalettesMessageComposer = nameof(
        SellablePetPalettesMessageComposer
    );
    public const string ShoutMessageComposer = nameof(ShoutMessageComposer);
    public const string ShowEnforceRoomCategoryDialogMessageComposer = nameof(
        ShowEnforceRoomCategoryDialogMessageComposer
    );
    public const string ShowMysteryBoxWaitMessageComposer = nameof(
        ShowMysteryBoxWaitMessageComposer
    );
    public const string SilverBalanceMessageComposer = nameof(SilverBalanceMessageComposer);
    public const string SleepMessageComposer = nameof(SleepMessageComposer);
    public const string SlideObjectBundleMessageComposer = nameof(SlideObjectBundleMessageComposer);
    public const string SnowWarGameTokensMessageComposer = nameof(SnowWarGameTokensMessageComposer);
    public const string SpecialRoomEffectMessageComposer = nameof(SpecialRoomEffectMessageComposer);
    public const string SpecialSystemChatMessageComposer = nameof(SpecialSystemChatMessageComposer);
    public const string SwitchAvatarResultMessageComposer = nameof(
        SwitchAvatarResultMessageComposer
    );
    public const string TalentLevelUpMessageComposer = nameof(TalentLevelUpMessageComposer);
    public const string TalentTrackLevelMessageComposer = nameof(TalentTrackLevelMessageComposer);
    public const string TalentTrackMessageComposer = nameof(TalentTrackMessageComposer);
    public const string TargetedOfferMessageComposer = nameof(TargetedOfferMessageComposer);
    public const string TargetedOfferNotFoundMessageComposer = nameof(
        TargetedOfferNotFoundMessageComposer
    );
    public const string TeleportRelinkResultMessageComposer = nameof(
        TeleportRelinkResultMessageComposer
    );
    public const string ThreadMessagesMessageComposer = nameof(ThreadMessagesMessageComposer);
    public const string ThumbnailStatusMessageComposer = nameof(ThumbnailStatusMessageComposer);
    public const string TradeNftAssetInventoryMessageComposer = nameof(
        TradeNftAssetInventoryMessageComposer
    );
    public const string TradeNftAssetsMessageComposer = nameof(TradeNftAssetsMessageComposer);
    public const string TradeOpenFailedMessageComposer = nameof(TradeOpenFailedMessageComposer);
    public const string TradeSilverFeeMessageComposer = nameof(TradeSilverFeeMessageComposer);
    public const string TradeSilverSetMessageComposer = nameof(TradeSilverSetMessageComposer);
    public const string TradingAcceptMessageComposer = nameof(TradingAcceptMessageComposer);
    public const string TradingCloseMessageComposer = nameof(TradingCloseMessageComposer);
    public const string TradingCompletedMessageComposer = nameof(TradingCompletedMessageComposer);
    public const string TradingConfirmationMessageComposer = nameof(
        TradingConfirmationMessageComposer
    );
    public const string TradingItemListMessageComposer = nameof(TradingItemListMessageComposer);
    public const string TradingNotOpenMessageComposer = nameof(TradingNotOpenMessageComposer);
    public const string TradingOpenMessageComposer = nameof(TradingOpenMessageComposer);
    public const string TradingOtherNotAllowedMessageComposer = nameof(
        TradingOtherNotAllowedMessageComposer
    );
    public const string TradingYouAreNotAllowedMessageComposer = nameof(
        TradingYouAreNotAllowedMessageComposer
    );
    public const string TraxSongInfoMessageComposer = nameof(TraxSongInfoMessageComposer);
    public const string TreasureHuntFailMessageComposer = nameof(TreasureHuntFailMessageComposer);
    public const string TreasureHuntFirstWinnerMessageComposer = nameof(
        TreasureHuntFirstWinnerMessageComposer
    );
    public const string TreasureHuntUpdateMessageComposer = nameof(
        TreasureHuntUpdateMessageComposer
    );
    public const string TryPhoneNumberResultMessageComposer = nameof(
        TryPhoneNumberResultMessageComposer
    );
    public const string TryVerificationCodeResultMessageComposer = nameof(
        TryVerificationCodeResultMessageComposer
    );
    public const string UniqueMachineIDMessageComposer = nameof(UniqueMachineIDMessageComposer);
    public const string UnknownIncoming_42SMessageComposer = nameof(
        UnknownIncoming_42SMessageComposer
    );
    public const string UnknownIncoming_42YMessageComposer = nameof(
        UnknownIncoming_42YMessageComposer
    );
    public const string UnknownIncoming_6IMessageComposer = nameof(
        UnknownIncoming_6IMessageComposer
    );
    public const string UnknownIncoming_78MessageComposer = nameof(
        UnknownIncoming_78MessageComposer
    );
    public const string UnknownIncoming_91VMessageComposer = nameof(
        UnknownIncoming_91VMessageComposer
    );
    public const string UnknownIncoming_A1MessageComposer = nameof(
        UnknownIncoming_A1MessageComposer
    );
    public const string UnknownIncoming_C18MessageComposer = nameof(
        UnknownIncoming_C18MessageComposer
    );
    public const string UnknownIncoming_C2xMessageComposer = nameof(
        UnknownIncoming_C2xMessageComposer
    );
    public const string UnknownIncoming_e2CMessageComposer = nameof(
        UnknownIncoming_e2CMessageComposer
    );
    public const string UnknownIncoming_E2QMessageComposer = nameof(
        UnknownIncoming_E2QMessageComposer
    );
    public const string UnknownIncoming_PZMessageComposer = nameof(
        UnknownIncoming_PZMessageComposer
    );
    public const string UnknownIncoming_Q1BMessageComposer = nameof(
        UnknownIncoming_Q1BMessageComposer
    );
    public const string UnknownIncoming_roMessageComposer = nameof(
        UnknownIncoming_roMessageComposer
    );
    public const string UnknownIncoming_U1dMessageComposer = nameof(
        UnknownIncoming_U1dMessageComposer
    );
    public const string UnknownIncoming_W1AMessageComposer = nameof(
        UnknownIncoming_W1AMessageComposer
    );
    public const string UnknownIncoming_Z1vMessageComposer = nameof(
        UnknownIncoming_Z1vMessageComposer
    );
    public const string UnreadForumsCountMessageComposer = nameof(UnreadForumsCountMessageComposer);
    public const string UnseenItemsMessageComposer = nameof(UnseenItemsMessageComposer);
    public const string UpdateMessageComposer = nameof(UpdateMessageComposer);
    public const string UpdateThreadMessageComposer = nameof(UpdateThreadMessageComposer);
    public const string UpgradeChestResultMessageComposer = nameof(
        UpgradeChestResultMessageComposer
    );
    public const string UseObjectMessageComposer = nameof(UseObjectMessageComposer);
    public const string UserBannedMessageComposer = nameof(UserBannedMessageComposer);
    public const string UserChangeMessageComposer = nameof(UserChangeMessageComposer);
    public const string UserChatlogMessageComposer = nameof(UserChatlogMessageComposer);
    public const string UserClassificationMessageComposer = nameof(
        UserClassificationMessageComposer
    );
    public const string UserEventCatsMessageComposer = nameof(UserEventCatsMessageComposer);
    public const string UserFlatCatsMessageComposer = nameof(UserFlatCatsMessageComposer);
    public const string UserGameAchievementsMessageComposer = nameof(
        UserGameAchievementsMessageComposer
    );
    public const string UserHabbiconsMessageComposer = nameof(UserHabbiconsMessageComposer);
    public const string UserHabbiconStatusChangedMessageComposer = nameof(
        UserHabbiconStatusChangedMessageComposer
    );
    public const string UserNameChangedMessageComposer = nameof(UserNameChangedMessageComposer);
    public const string UserNftChatStylesMessageComposer = nameof(UserNftChatStylesMessageComposer);
    public const string UserNftWardrobeMessageComposer = nameof(UserNftWardrobeMessageComposer);
    public const string UserNftWardrobeSelectionMessageComposer = nameof(
        UserNftWardrobeSelectionMessageComposer
    );
    public const string UserObjectMessageComposer = nameof(UserObjectMessageComposer);
    public const string UserPurchasableChatStyleChangedMessageComposer = nameof(
        UserPurchasableChatStyleChangedMessageComposer
    );
    public const string UserPurchasableChatStylesMessageComposer = nameof(
        UserPurchasableChatStylesMessageComposer
    );
    public const string UserRemoveMessageComposer = nameof(UserRemoveMessageComposer);
    public const string UserRightsMessageComposer = nameof(UserRightsMessageComposer);
    public const string UsersMessageComposer = nameof(UsersMessageComposer);
    public const string UserSongDisksInventoryMessageComposer = nameof(
        UserSongDisksInventoryMessageComposer
    );
    public const string UserTypingMessageComposer = nameof(UserTypingMessageComposer);
    public const string UserUnbannedFromRoomMessageComposer = nameof(
        UserUnbannedFromRoomMessageComposer
    );
    public const string UserUpdateMessageComposer = nameof(UserUpdateMessageComposer);
    public const string VariableFxConfigsMessageComposer = nameof(VariableFxConfigsMessageComposer);
    public const string VariableFxConfigsRemovedMessageComposer = nameof(
        VariableFxConfigsRemovedMessageComposer
    );
    public const string VariableFxStatusMessageComposer = nameof(VariableFxStatusMessageComposer);
    public const string VariableFxStatusRemovedMessageComposer = nameof(
        VariableFxStatusRemovedMessageComposer
    );
    public const string VariableLeaderboardChunkUpdateMessageComposer = nameof(
        VariableLeaderboardChunkUpdateMessageComposer
    );
    public const string VariableLeaderboardSnapshotMessageComposer = nameof(
        VariableLeaderboardSnapshotMessageComposer
    );
    public const string VoucherRedeemErrorMessageComposer = nameof(
        VoucherRedeemErrorMessageComposer
    );
    public const string VoucherRedeemOkMessageComposer = nameof(VoucherRedeemOkMessageComposer);
    public const string WardrobeMessageComposer = nameof(WardrobeMessageComposer);
    public const string WeeklyCompetitiveFriendsLeaderboardMessageComposer = nameof(
        WeeklyCompetitiveFriendsLeaderboardMessageComposer
    );
    public const string WeeklyCompetitiveLeaderboardMessageComposer = nameof(
        WeeklyCompetitiveLeaderboardMessageComposer
    );
    public const string WeeklyGameRewardMessageComposer = nameof(WeeklyGameRewardMessageComposer);
    public const string WeeklyGameRewardWinnersMessageComposer = nameof(
        WeeklyGameRewardWinnersMessageComposer
    );
    public const string WhisperMessageComposer = nameof(WhisperMessageComposer);
    public const string WiredAllVariableHoldersMessageComposer = nameof(
        WiredAllVariableHoldersMessageComposer
    );
    public const string WiredAllVariablesDiffsMessageComposer = nameof(
        WiredAllVariablesDiffsMessageComposer
    );
    public const string WiredAllVariablesHashMessageComposer = nameof(
        WiredAllVariablesHashMessageComposer
    );
    public const string WiredClickSettingsMessageComposer = nameof(
        WiredClickSettingsMessageComposer
    );
    public const string WiredClickUserResponseMessageComposer = nameof(
        WiredClickUserResponseMessageComposer
    );
    public const string WiredContractContentsMessageComposer = nameof(
        WiredContractContentsMessageComposer
    );
    public const string WiredContractUpdateResultMessageComposer = nameof(
        WiredContractUpdateResultMessageComposer
    );
    public const string WiredEnvironmentMessageComposer = nameof(WiredEnvironmentMessageComposer);
    public const string WiredErrorLogsMessageComposer = nameof(WiredErrorLogsMessageComposer);
    public const string WiredFurniActionMessageComposer = nameof(WiredFurniActionMessageComposer);
    public const string WiredFurniAddonMessageComposer = nameof(WiredFurniAddonMessageComposer);
    public const string WiredFurniConditionMessageComposer = nameof(
        WiredFurniConditionMessageComposer
    );
    public const string WiredFurniHighlightMessageComposer = nameof(
        WiredFurniHighlightMessageComposer
    );
    public const string WiredFurniSelectorMessageComposer = nameof(
        WiredFurniSelectorMessageComposer
    );
    public const string WiredFurniTransparencyMessageComposer = nameof(
        WiredFurniTransparencyMessageComposer
    );
    public const string WiredFurniTriggerMessageComposer = nameof(WiredFurniTriggerMessageComposer);
    public const string WiredFurniVariableMessageComposer = nameof(
        WiredFurniVariableMessageComposer
    );
    public const string WiredFurniVisualizationStateMessageComposer = nameof(
        WiredFurniVisualizationStateMessageComposer
    );
    public const string WiredLinkConfigurationInvalidatedMessageComposer = nameof(
        WiredLinkConfigurationInvalidatedMessageComposer
    );
    public const string WiredLinkConfigurationMessageComposer = nameof(
        WiredLinkConfigurationMessageComposer
    );
    public const string WiredLinkConnectionsMessageComposer = nameof(
        WiredLinkConnectionsMessageComposer
    );
    public const string WiredLinkOpenMessageComposer = nameof(WiredLinkOpenMessageComposer);
    public const string WiredLinkOperationResultMessageComposer = nameof(
        WiredLinkOperationResultMessageComposer
    );
    public const string WiredMenuErrorMessageComposer = nameof(WiredMenuErrorMessageComposer);
    public const string WiredMovementsMessageComposer = nameof(WiredMovementsMessageComposer);
    public const string WiredOpenContractMessageComposer = nameof(WiredOpenContractMessageComposer);
    public const string WiredPermissionsMessageComposer = nameof(WiredPermissionsMessageComposer);
    public const string WiredRewardResultMessageComposer = nameof(WiredRewardResultMessageComposer);
    public const string WiredRoomLogsMessageComposer = nameof(WiredRoomLogsMessageComposer);
    public const string WiredRoomSettingsMessageComposer = nameof(WiredRoomSettingsMessageComposer);
    public const string WiredRoomStatsMessageComposer = nameof(WiredRoomStatsMessageComposer);
    public const string WiredSaveSuccessMessageComposer = nameof(WiredSaveSuccessMessageComposer);
    public const string WiredSetUserPermanentVariableResultMessageComposer = nameof(
        WiredSetUserPermanentVariableResultMessageComposer
    );
    public const string WiredTradeCancelledMessageComposer = nameof(
        WiredTradeCancelledMessageComposer
    );
    public const string WiredTradeCompletedMessageComposer = nameof(
        WiredTradeCompletedMessageComposer
    );
    public const string WiredTradeInitiateMessageComposer = nameof(
        WiredTradeInitiateMessageComposer
    );
    public const string WiredTradeItemsUpdateMessageComposer = nameof(
        WiredTradeItemsUpdateMessageComposer
    );
    public const string WiredTradeTransactionNotificationMessageComposer = nameof(
        WiredTradeTransactionNotificationMessageComposer
    );
    public const string WiredTransactionFailMessageComposer = nameof(
        WiredTransactionFailMessageComposer
    );
    public const string WiredTransactionLogDetailsMessageComposer = nameof(
        WiredTransactionLogDetailsMessageComposer
    );
    public const string WiredTransactionLogListMessageComposer = nameof(
        WiredTransactionLogListMessageComposer
    );
    public const string WiredTransactionSuccessMessageComposer = nameof(
        WiredTransactionSuccessMessageComposer
    );
    public const string WiredUserHighlightMessageComposer = nameof(
        WiredUserHighlightMessageComposer
    );
    public const string WiredUserPermanentVariablesMessageComposer = nameof(
        WiredUserPermanentVariablesMessageComposer
    );
    public const string WiredUserTransparencyMessageComposer = nameof(
        WiredUserTransparencyMessageComposer
    );
    public const string WiredUserVariablesListMessageComposer = nameof(
        WiredUserVariablesListMessageComposer
    );
    public const string WiredUserVisualizationStateMessageComposer = nameof(
        WiredUserVisualizationStateMessageComposer
    );
    public const string WiredValidationErrorMessageComposer = nameof(
        WiredValidationErrorMessageComposer
    );
    public const string WiredVariablesForObjectMessageComposer = nameof(
        WiredVariablesForObjectMessageComposer
    );
    public const string WiredWebApiKeyResultMessageComposer = nameof(
        WiredWebApiKeyResultMessageComposer
    );
    public const string YouAreControllerMessageComposer = nameof(YouAreControllerMessageComposer);
    public const string YouAreNotControllerMessageComposer = nameof(
        YouAreNotControllerMessageComposer
    );
    public const string YouAreNotSpectatorMessageComposer = nameof(
        YouAreNotSpectatorMessageComposer
    );
    public const string YouAreOwnerMessageComposer = nameof(YouAreOwnerMessageComposer);
    public const string YouArePlayingGameMessageComposer = nameof(YouArePlayingGameMessageComposer);
    public const string YouAreSpectatorMessageComposer = nameof(YouAreSpectatorMessageComposer);
    public const string YoutubeControlVideoMessageComposer = nameof(
        YoutubeControlVideoMessageComposer
    );
    public const string YoutubeDisplayPlaylistsMessageComposer = nameof(
        YoutubeDisplayPlaylistsMessageComposer
    );
    public const string YoutubeDisplayVideoMessageComposer = nameof(
        YoutubeDisplayVideoMessageComposer
    );

    #endregion

    // Turbo's own extensions; see the note on MessageEvent.
    #region Turbo
    public const string TurboServerCapabilitiesMessageComposer = nameof(
        TurboServerCapabilitiesMessageComposer
    );
    public const string TurboPermissionNodesMessageComposer = nameof(
        TurboPermissionNodesMessageComposer
    );
    public const string TurboCommandTreeMessageComposer = nameof(TurboCommandTreeMessageComposer);
    public const string TurboCommandSuggestionsMessageComposer = nameof(
        TurboCommandSuggestionsMessageComposer
    );
    public const string TurboStarterRoomCameraMessageComposer = nameof(
        TurboStarterRoomCameraMessageComposer
    );
    public const string TurboStarterRoomPictureResultMessageComposer = nameof(
        TurboStarterRoomPictureResultMessageComposer
    );
    public const string TurboNoticeMessageComposer = nameof(TurboNoticeMessageComposer);
    public const string TurboClientModulesMessageComposer = nameof(
        TurboClientModulesMessageComposer
    );
    public const string TurboPluginMessagesMessageComposer = nameof(
        TurboPluginMessagesMessageComposer
    );
    public const string TurboWebSessionMessageComposer = nameof(TurboWebSessionMessageComposer);
    #endregion
}

namespace Turbo.Primitives.Rooms.Wired;

/// <summary>The texts a wired editor shows when a save is refused (<c>WiredValidationError</c>).</summary>
public static class WiredSaveErrors
{
    /// <summary>This server's own, for a refusal the hotel's texts have no word for.</summary>
    public const string GENERIC = "wired.validation.error";

    /// <summary>
    /// A furni source the slot does not offer. The hotel texts have no entry for it, so Habbo's
    /// editor shows the raw key (official client capture 2026-10-20).
    /// </summary>
    public const string INVALID_FURNI_SOURCE = "wiredfurni.error.invalid_furni_source";

    /// <summary>
    /// More furni sources than the box has slots: Furni Picks saved with one (official client
    /// capture 2026-10-25, 5 of 5; no hotel text, the editor says "Update failed").
    /// </summary>
    public const string INVALID_FURNI_SOURCE_COUNT = "wiredfurni.error.invalid_furni_source_count";

    /// <summary>A user source the slot does not offer (official client capture 2026-10-22).</summary>
    public const string INVALID_USER_SOURCE = "wiredfurni.error.invalid_user_source";

    /// <summary>"Can only select WIRED Conditions and Add-Ons!": Condition Evaluation's picks.</summary>
    public const string CONDITION_EVALUATION_FURNI = "wiredfurni.error.condition_evaluation_furni";

    /// <summary>"Can only select invisible click furniture."</summary>
    public const string REQUIRE_CLICK_TILES = "wiredfurni.error.require_click_tiles";

    /// <summary>
    /// "Achievement not allowed. Staff needs to configure the enabled achievements in an
    /// Achievement Enabler wired add-on"
    /// </summary>
    public const string ACHIEVEMENT_NOT_ALLOWED = "wiredfurni.error.achievement_not_allowed";

    /// <summary>"Invalid Web API keys": a Web API add-on saved with a key its box did not issue.</summary>
    public const string INVALID_API_KEYS = "wiredfurni.error.invalid_api_keys";

    /// <summary>
    /// "Placements are not allowed for the selected furni type. You can only select Builders Club
    /// furniture that do not have advanced functionality."
    /// </summary>
    public const string FURNI_CAN_NOT_BE_CLONED = "wiredfurni.error.furni_can_not_be_cloned";

    /// <summary>
    /// Set Visibility saved with a transparency other than 0 or 100. The hotel texts have no
    /// entry for it, so Habbo's editor shows the raw key (official client capture 2026-10-20).
    /// </summary>
    public const string SET_FURNI_TRANSPARENCY_INVALID_TRANSPARENCY =
        "wiredfurni.error.set_furni_transparency.invalid_transparency";

    /// <summary>"Variable name length must be between 1 and 40 characters."</summary>
    public const string VARIABLE_NAME_LENGTH = "wiredfurni.error.variables.name_length";

    /// <summary>"Variable name must only have letters, numbers, or "_" characters."</summary>
    public const string VARIABLE_NAME_SYNTAX = "wiredfurni.error.variables.name_syntax";

    /// <summary>"Variable name is already in use in this room, please choose another one!"</summary>
    public const string VARIABLE_NAME_UNIQUE = "wiredfurni.error.variables.name_uniq";

    /// <summary>"This room reached the limit of permanent variables for this variable type."</summary>
    public const string VARIABLE_PERMANENT_LIMIT = "wiredfurni.error.variables.permanent_limit";

    /// <summary>
    /// "Only the owner of this wired variable or room owner has the permission to make this change."
    /// </summary>
    public const string VARIABLE_OWNER_OR_ROOM_OWNER_ONLY =
        "wiredfurni.error.variables.permissions.2";

    /// <summary>"Only the owner of this wired variable has the permission to make this change."</summary>
    public const string VARIABLE_OWNER_ONLY = "wiredfurni.error.variables.permissions.1";

    /// <summary>"Please select a valid reference variable."</summary>
    public const string VARIABLE_REFERENCE_INVALID = "wiredfurni.error.variables.reference.valid";

    /// <summary>"Referencing to a variable in the same room is not allowed."</summary>
    public const string VARIABLE_REFERENCE_SAME_ROOM =
        "wiredfurni.error.variables.reference.same_room";

    /// <summary>"A reference to this variable already exists in this room."</summary>
    public const string VARIABLE_REFERENCE_ALREADY_EXISTS =
        "wiredfurni.error.variables.reference.already_exists";

    /// <summary>"Invalid availability": one the box's editor does not offer.</summary>
    public const string VARIABLE_INVALID_AVAILABILITY =
        "wiredfurni.error.variables.invalid_availability";

    /// <summary>"You can only set up shared variables in your own room."</summary>
    public const string VARIABLE_SHARED_OWN_ROOM = "wiredfurni.error.variables.shared_var_own_room";

    /// <summary>"You cannot select a pointer variable in this context."</summary>
    public const string VARIABLE_REQUIRES_EXECUTION_CONTEXT =
        "wiredfurni.error.variables.requires_execution_context";

    /// <summary>
    /// Sent by Habbo for a Pointer built on a variable that is not a context one (official client
    /// capture 2026-12-21, qlab-ctx29 v4). The hotel's text is filed under
    /// <c>wiredfurni.error.variables.variables.variables.missing_variable</c>: "Invalid or missing
    /// variable furni pick."
    /// </summary>
    public const string VARIABLE_MISSING = "wiredfurni.error.variables.missing_variable";

    /// <summary>"A username can not be longer than %max_username_length% characters!"</summary>
    public const string USERNAME_LENGTH = "wiredfurni.error.username_length";

    /// <summary>"Can have no more than %max_usernames% usernames!"</summary>
    public const string USERNAMES_COUNT = "wiredfurni.error.usernames_count";

    /// <summary>"You can not capture the same variable twice in one phrase"</summary>
    public const string CAPTURER_DUPLICATE = "wiredfurni.error.capturer.duplicate";

    /// <summary>"Each capturer must be unique in this wired stack"</summary>
    public const string CAPTURE_DESTINATION_CONFLICT = "wiredfurni.error.link.destination_conflict";

    /// <summary>"Can only select counter furni."</summary>
    public const string REQUIRE_COUNTER_FURNI = "wiredfurni.error.require_counter_furni";

    /// <summary>"Can only select antenna furni."</summary>
    public const string REQUIRE_ANTENNA_FURNI = "wiredfurni.error.require_antenna_furni";

    /// <summary>
    /// "Can only select chests." with the note that WIRED Effects need a Wired chest, not a
    /// normal one.
    /// </summary>
    public const string REQUIRE_CHESTS = "wiredfurni.error.require_chests";

    /// <summary>"Can only select credit chests." with the same note.</summary>
    public const string REQUIRE_COIN_CHESTS = "wiredfurni.error.require_coin_chests";

    /// <summary>"Can only select furni chests." with the same note.</summary>
    public const string REQUIRE_FURNI_CHESTS = "wiredfurni.error.require_furni_chests";

    /// <summary>"Misconfigured contract": a custom contract that neither asks nor gives anything.</summary>
    public const string MISCONFIGURED_CONTRACT = "wiredfurni.error.misconfigured_contract";

    /// <summary>"Can only select contracts!"</summary>
    public const string REQUIRE_CONTRACTS = "wiredfurni.error.require_contracts";

    /// <summary>
    /// "Can only select contracts! You can also select the WIRED Effect if no contract was
    /// involved in the transaction"
    /// </summary>
    public const string REQUIRE_CONTRACTS_OR_TRADE_WIRED =
        "wiredfurni.error.require_contracts_or_trade_wired";

    /// <summary>"Select at least one WIRED Link." (refuses a pick that is not a Link: official client capture 2026-10-21).</summary>
    public const string REQUIRE_LINK_FURNI = "wiredfurni.error.require_link_furni";

    /// <summary>A dataframe the Link boxes cannot read back.</summary>
    public const string LINK_INVALID_DATAFRAME = "wiredfurni.error.link.invalid_dataframe";

    /// <summary>A dataframe key that is empty or too long.</summary>
    public const string LINK_KEY_LENGTH = "wiredfurni.error.link.key_length";

    /// <summary>A dataframe whose rows together are over the text limit.</summary>
    public const string LINK_CONFIGURATION_TOO_LARGE =
        "wiredfurni.error.link.configuration_too_large";

    /// <summary>A received value captured into a variable that cannot hold it.</summary>
    public const string LINK_INVALID_CAPTURE_VARIABLE =
        "wiredfurni.error.link.invalid_capture_variable";

    /// <summary>"Wired texts can be at most %limit% characters."</summary>
    public const string TOO_MUCH_TEXT = "wiredfurni.error.too_much_text";

    /// <summary>"Picked an invalid effect!", for a Freeze effect the editor does not offer (actiontypes/_-Q1s.as:43-47, AS3 WIN63-202610131318).</summary>
    public const string INVALID_FREEZE_EFFECT = "wiredfurni.error.invalid_freeze_effect";

    /// <summary>"Hand item type is not allowed!"</summary>
    public const string INVALID_HANDITEM_TYPE = "wiredfurni.error.invalid_handitem_type";

    /// <summary>A Variable Leaderboard saved with a setting its editor does not offer.</summary>
    public const string VARIABLE_LEADERBOARD_INVALID_CONFIGURATION =
        "wiredfurni.error.variable_leaderboard.invalid_configuration";

    /// <summary>One Variable Leaderboard more than a room may hold.</summary>
    public const string VARIABLE_LEADERBOARD_ROOM_LIMIT =
        "wiredfurni.error.variable_leaderboard.room_limit";

    /// <summary>A Variable Leaderboard with more choices than it may list.</summary>
    public const string VARIABLE_LEADERBOARD_TOO_MANY_CHOICES =
        "wiredfurni.error.variable_leaderboard.too_many_choices";

    /// <summary>"Can only select wired room linkers!"</summary>
    public const string REQUIRE_ROOM_LINKER = "wiredfurni.error.require_room_linker";

    /// <summary>"Can not select temporary furni in Wired."</summary>
    public const string TEMP_FURNI_NOT_ALLOWED = "wiredfurni.error.temp_furni_not_allowed";

    /// <summary>"Chest name is not allowed"</summary>
    public const string UNACCEPTABLE_CHEST_NAME = "wiredfurni.error.unacceptable_chest_name";

    /// <summary>"Chest description is not allowed"</summary>
    public const string UNACCEPTABLE_CHEST_DESC = "wiredfurni.error.unacceptable_chest_desc";

    /// <summary>"The following products/badges do not exist: %products%"</summary>
    public const string INVALID_REWARD_PRODUCTS = "wiredfurni.error.invalid_reward_products";

    /// <summary>"Placeholder length must be between 1 and 40 characters."</summary>
    public const string PLACEHOLDER_NAME_LENGTH = "wiredfurni.error.placeholder.name_length";

    /// <summary>"Placeholder must only have letters, numbers, or "_" characters."</summary>
    public const string PLACEHOLDER_NAME_SYNTAX = "wiredfurni.error.placeholder.name_syntax";

    /// <summary>"The placeholder trigger_text is reserved for the received message or chat."</summary>
    public const string PLACEHOLDER_RESERVED = "wiredfurni.error.placeholder.reserved";

    /// <summary>"Delimiter can not be empty"</summary>
    public const string PLACEHOLDER_DELIMITER_EMPTY =
        "wiredfurni.error.placeholder.delimiter_empty";

    /// <summary>
    /// "Steady Color Tint only works on BC or temporary furniture. Normal furniture cannot use
    /// this setting."
    /// </summary>
    public const string SET_FURNI_HIGHLIGHT_NORMAL_FURNI =
        "wiredfurni.error.set_furni_highlight.normal_furni";

    /// <summary>"Brighten only supports the Pulsating animation."</summary>
    public const string SET_FURNI_HIGHLIGHT_PULSE_ONLY =
        "wiredfurni.error.set_furni_highlight.pulse_only";

    /// <summary>
    /// A strength past 0 to 100, or a Darken or Brighten strength the hotel does not offer (no
    /// text on Habbo: the key shows).
    /// </summary>
    public const string SET_FURNI_HIGHLIGHT_INVALID_STRENGTH =
        "wiredfurni.error.set_furni_highlight.invalid_strength";

    /// <summary>A colour past 24 bits (no text on Habbo: the key shows).</summary>
    public const string SET_FURNI_HIGHLIGHT_INVALID_COLOR =
        "wiredfurni.error.set_furni_highlight.invalid_color";

    /// <summary>A highlight type past the six the editor offers (no text on Habbo: the key shows).</summary>
    public const string SET_FURNI_HIGHLIGHT_INVALID_TYPE =
        "wiredfurni.error.set_furni_highlight.invalid_type";

    /// <summary>"Select UI furniture"</summary>
    public const string REQUIRE_UI_FURNITURE = "wiredfurni.error.require_ui_furniture";

    /// <summary>"Choose between 1 and 10 valid UI inputs"</summary>
    public const string UI_INPUTS_INVALID = "wiredfurni.error.ui.inputs_invalid";

    /// <summary>A Context Menu Item saved with the button id another one in the room has.</summary>
    public const string CONTEXT_MENU_DUPLICATE_ID = "wiredfurni.error.context_menu.duplicate_id";

    /// <summary>A button id that is empty, too long or has other characters than its editor takes.</summary>
    public const string CONTEXT_MENU_INVALID_ID = "wiredfurni.error.context_menu.invalid_id";

    /// <summary>A "User clicks context menu" saved for a button the room does not have.</summary>
    public const string CONTEXT_MENU_INVALID_ITEM = "wiredfurni.error.context_menu.invalid_item";

    /// <summary>A variable condition of a Context Menu Item that cannot be asked.</summary>
    public const string CONTEXT_MENU_INVALID_PREDICATE =
        "wiredfurni.error.context_menu.invalid_predicate";

    /// <summary>A Context Menu Item for nobody and nothing.</summary>
    public const string CONTEXT_MENU_INVALID_RESTRICTIONS =
        "wiredfurni.error.context_menu.invalid_restrictions";

    /// <summary>A Context Menu Item without a text, or with one that is too long.</summary>
    public const string CONTEXT_MENU_INVALID_TEXT = "wiredfurni.error.context_menu.invalid_text";

    /// <summary>"Select an active group that you own"</summary>
    public const string GROUP_NOT_OWNED = "wiredfurni.error.group_not_owned";

    /// <summary>"The selected delay is invalid.", for a delay on an effect that can have none.</summary>
    public const string INVALID_DELAY = "wiredfurni.error.invalid_delay";

    /// <summary>"Select a valid speech indicator colour."</summary>
    public const string SPEECH_VISIBILITY_INVALID_COLOR =
        "wiredfurni.error.speech_visibility.invalid_color";

    /// <summary>"Select a valid Trax pack"</summary>
    public const string TRAX_SOUND_INVALID_CONFIGURATION =
        "wiredfurni.error.trax_sound.invalid_configuration";

    /// <summary>"Place the selected Trax pack in the room before saving"</summary>
    public const string TRAX_SOUND_PACK_NOT_IN_ROOM =
        "wiredfurni.error.trax_sound.pack_not_in_room";

    /// <summary>"Select an allowed effect"</summary>
    public const string USER_EFFECT_INVALID_EFFECT = "wiredfurni.error.user_effect.invalid_effect";

    /// <summary>"Enter a non-negative effect ID that is not blocked"</summary>
    public const string USER_EFFECT_INVALID_SANDBOX_EFFECT =
        "wiredfurni.error.user_effect.invalid_sandbox_effect";

    /// <summary>"Select FX furniture"</summary>
    public const string USER_EFFECT_REQUIRE_FX_FURNI =
        "wiredfurni.error.user_effect.require_fx_furni";
}

using System.Collections.Generic;
using Turbo.Primitives.Players.Enums;

namespace Turbo.Primitives.Players.Permissions;

/// <summary>
/// Registers every node in <see cref="PermissionNodes"/> and every key in
/// <see cref="PermissionMetaKeys"/>. The client levels are the <c>hasSecurity(n)</c> thresholds
/// the Flash client gates the same feature on (<c>docs/permissions-client-gates.md</c>, and
/// <c>docs/permissions.md</c> §17 for the ones found later), and the perks are the codes it reads
/// (<c>docs/permissions-client-perks.md</c>). The perk refusals are the texts the server sent
/// before permissions existed.
/// </summary>
public sealed class CorePermissionNodeSource : IPermissionNodeSource
{
    public string? Prefix => null;

    public IEnumerable<PermissionNodeDefinition> Nodes { get; } =
    [
        new(
            PermissionNodes.TRADE,
            "Trade with other players.",
            Perk: PlayerPerkFlags.Trade,
            PerkRefusal: "requirement.unfulfilled.citizenship_level_3"
        ),
        new(
            PermissionNodes.NAME_CHANGE,
            "Change one's own name (the paid name change). Denied, the client says the player is banned from it.",
            GrantedByDefault: true
        ),
        new(
            PermissionNodes.Room.CONTROL_ANY,
            "Control every room as its owner.",
            SecurityLevelType.Moderator
        ),
        new(
            PermissionNodes.Room.FURNI_STEAL,
            "Pick up somebody else's furni into their own inventory."
        ),
        new(
            PermissionNodes.Room.FURNI_PICKUP_ANY,
            "Pick up anyone's furni from the info stand.",
            SecurityLevelType.Moderator
        ),
        new(PermissionNodes.Room.ENTER_LOCKED, "Enter a room past its doorbell or password."),
        new(PermissionNodes.Room.ENTER_FULL, "Enter a room that is at capacity."),
        new(PermissionNodes.Room.ENTER_HIDDEN, "Enter a room hidden by Builders Club."),
        new(
            PermissionNodes.Room.MODERATE_ANY,
            "Kick, mute and ban in any room, whatever its moderation settings.",
            SecurityLevelType.Employee
        ),
        new(
            PermissionNodes.Room.FLOORPLAN_SAVE_WITHOUT_CLUB,
            "Save a floor plan without a Builders Club membership.",
            SecurityLevelType.Employee
        ),
        new(
            PermissionNodes.Room.FLOORPLAN_LARGE,
            "Save floor plans past the standard area limit.",
            Perk: PlayerPerkFlags.BuilderAtWork,
            PerkRefusal: "requirement.unfulfilled.group_membership"
        ),
        new(
            PermissionNodes.Room.EVENT_EDIT_ANY,
            "Edit or end the event of any room.",
            SecurityLevelType.Moderator
        ),
        new(
            PermissionNodes.Room.FURNI_RENT_CANCEL_ANY,
            "Cancel anyone's rent of a rentable space.",
            SecurityLevelType.Moderator
        ),
        new(
            PermissionNodes.Room.FURNI_BRANDING,
            "Save the branding of ad furni.",
            SecurityLevelType.Employee
        ),
        new(
            PermissionNodes.Room.FURNI_CUSTOM_VARIABLES,
            "Edit a furni's custom variables from the info stand.",
            SecurityLevelType.Moderator
        ),
        new(
            PermissionNodes.Room.FURNI_YOUTUBE_ANY,
            "Control a YouTube display the player does not own.",
            SecurityLevelType.Employee
        ),
        new(
            PermissionNodes.Room.FURNI_VIMEO_EDIT,
            "Set the video of a Vimeo display.",
            SecurityLevelType.Moderator
        ),
        new(
            PermissionNodes.Room.WIRED_WEB_API_KEYS_ANY,
            "See, generate and save the Web API add-on keys of a room one does not own.",
            ExplicitOnly: true
        ),
        new(
            PermissionNodes.Items.REVERSE,
            "Move a furni or a currency back to where it was before a movement, through a plugin that undoes it.",
            ExplicitOnly: true
        ),
        new(
            PermissionNodes.Catalog.BUILDERS_CLUB_WITHOUT_MEMBERSHIP,
            "Open the Builders Club catalog without a membership.",
            SecurityLevelType.Moderator
        ),
        new(
            PermissionNodes.Catalog.GUILD_ANY_GROUP,
            "Buy group furni and forums for any group, not only their own.",
            SecurityLevelType.Employee
        ),
        new(
            PermissionNodes.Catalog.GIFT_HIDE_SENDER,
            "Send a gift without their face on it.",
            SecurityLevelType.Moderator
        ),
        new(
            PermissionNodes.Navigator.CATEGORY_STAFF,
            "See and use staff-only navigator categories.",
            SecurityLevelType.Community
        ),
        new(
            PermissionNodes.Navigator.STAFF_PICK,
            "Mark rooms as staff picks.",
            SecurityLevelType.Community
        ),
        new(
            PermissionNodes.Navigator.PUBLIC_MANAGE,
            "Edit the navigator's Public tab in the admin panel: its categories and the rooms in them."
        ),
        new(
            PermissionNodes.Campaign.CALENDAR_FORCE_OPEN,
            "Open any door of the campaign calendar with its staff force open, missed and future ones too."
        ),
        new(
            PermissionNodes.Moderation.TOOL,
            "Use the moderation tool.",
            SecurityLevelType.Moderator
        ),
        new(
            PermissionNodes.Approvals.DECIDE,
            "Approve or deny actions waiting for a person's yes (an assistant's or a plugin's), when they name no node of their own."
        ),
        new(
            PermissionNodes.Approvals.VIEW,
            "See the Approvals inbox in the admin panel: what was asked, by whom and what became of it."
        ),
        new(
            PermissionNodes.Moderation.FILTER_MANAGE,
            "Change the hotel's word filter in the admin panel: add words and take them off."
        ),
        new(PermissionNodes.Wired.MENU, "Open the wired menu.", SecurityLevelType.Employee),
        new(
            PermissionNodes.Client.INSPECTOR,
            "Use the client's extension inspector: alt-click a window element for its template key and the plugins' patches on it.",
            ClientVisible: true
        ),
        new(
            PermissionNodes.Guild.DELETE_ANY,
            "Delete any group, not only their own.",
            SecurityLevelType.Moderator
        ),
        new(PermissionNodes.Chat.SPEAK, "Speak at all. Denied by a hotel mute."),
        new(
            PermissionNodes.Command.COMMANDS,
            "Use :commands to list the chat commands you may use.",
            GrantedByDefault: true
        ),
        new(
            PermissionNodes.Command.KICK,
            "Use :kick. The room's own rules still decide who may kick whom.",
            GrantedByDefault: true
        ),
        new(
            PermissionNodes.Command.LOG,
            "Have every chat command you use written to the command log."
        ),
        new(
            PermissionNodes.Command.MUTE,
            "Use :mute. The room's own rules still decide who may mute whom.",
            GrantedByDefault: true
        ),
        new(
            PermissionNodes.Command.PICKALL,
            "Use :pickall to pick up all your own furni in the room.",
            GrantedByDefault: true
        ),
        new(
            PermissionNodes.Command.PICKALLBC,
            "Use :pickallbc to give back all your Builders Club furni in the room.",
            GrantedByDefault: true
        ),
        new(
            PermissionNodes.Command.EJECTALL,
            "Use :ejectall. The room's own rules still decide who may eject other people's furni.",
            GrantedByDefault: true
        ),
        new(
            PermissionNodes.Command.EJECTPETS,
            "Use :ejectpets. Only the room's owner may send other people's pets home.",
            GrantedByDefault: true
        ),
        new(
            PermissionNodes.Command.RESETSCORES,
            "Use :resetscores. Only someone with rights in the room may empty its leaderboards.",
            GrantedByDefault: true
        ),
        new(
            PermissionNodes.Command.MUTEPETS,
            "Use :mutepets to stop or start hearing pets talk.",
            GrantedByDefault: true
        ),
        new(
            PermissionNodes.Command.MUTEBOTS,
            "Use :mutebots to stop or start hearing bots talk.",
            GrantedByDefault: true
        ),
        new(
            PermissionNodes.Command.CONFIRM,
            "Use :confirm to go ahead with a command that asked to be confirmed.",
            GrantedByDefault: true
        ),
        new(
            PermissionNodes.Command.BAN,
            "Use :ban to keep a player out of the hotel for a time, or for good."
        ),
        new(PermissionNodes.Command.UNBAN, "Use :unban to lift a hotel ban."),
        new(
            PermissionNodes.Command.SILENCE,
            "Use :silence to stop a player speaking anywhere in the hotel for a time."
        ),
        new(
            PermissionNodes.Command.TRADELOCK,
            "Use :tradelock to stop a player trading for a time."
        ),
        new(
            PermissionNodes.Command.SAFETYLOCK,
            "Use :safetylock and :unsafetylock to lock or unlock a player's account."
        ),
        new(
            PermissionNodes.Command.DISCONNECT,
            "Use :disconnect to close a player's connection to the hotel."
        ),
        new(PermissionNodes.Command.WARN, "Use :warn to send a player a moderator's message."),
        new(PermissionNodes.Command.ALERT, "Use :alert to send a player a pop-up message."),
        new(
            PermissionNodes.Command.ALERT_MASS,
            "Aim :alert, :warn and :popup at @room or @online. Always logged."
        ),
        new(
            PermissionNodes.Command.ROOMALERT,
            "Use :roomalert to send everyone in the room a pop-up message."
        ),
        new(
            PermissionNodes.Command.HOTELALERT,
            "Use :hotelalert to send everyone online a pop-up message."
        ),
        new(
            PermissionNodes.Command.EVENTALERT,
            "Use :eventalert to tell the hotel an event is on in this room."
        ),
        new(PermissionNodes.Command.POPUP, "Use :popup to show a player a picture in a pop-up."),
        new(
            PermissionNodes.Command.WHOIS,
            "Use :whois to look up a player: where they are, their groups and balances."
        ),
        new(PermissionNodes.Command.FOLLOW, "Use :follow to go to the room a player is in."),
        new(
            PermissionNodes.Command.SUMMON,
            "Use :summon to bring a player to the room you are in."
        ),
        new(PermissionNodes.Command.GIVE, "Use :give to add to, or take from, a player's balance."),
        new(PermissionNodes.Command.GIVEBADGE, "Use :givebadge to give a player a badge."),
        new(PermissionNodes.Command.TAKEBADGE, "Use :takebadge to take a badge from a player."),
        new(
            PermissionNodes.Command.GIVECHATSTYLE,
            "Use :givechatstyle to give a player a chat style that has to be owned."
        ),
        new(
            PermissionNodes.Command.TAKECHATSTYLE,
            "Use :takechatstyle to take an owned chat style from a player."
        ),
        new(
            PermissionNodes.Command.GIVEITEM,
            "Use :giveitem to put furniture in a player's inventory."
        ),
        new(
            PermissionNodes.Command.GIFT,
            "Use :gift to send a player a present from the hotel, with a note and a badge."
        ),
        new(
            PermissionNodes.Command.GIVE_MASS,
            "Aim :give, :givebadge, :takebadge, :giveitem and :gift at @room or @online. Always logged."
        ),
        new(
            PermissionNodes.Command.GROUP,
            "Use :group to add a player to a permission group, or remove them."
        ),
        new(
            PermissionNodes.Command.PERM,
            "Use :perm to check why a player does or does not hold a permission."
        ),
        new(PermissionNodes.Command.STATUS, "Use :status to see how the hotel is running."),
        new(PermissionNodes.Command.ONLINE, "Use :online to see how many players are online."),
        new(PermissionNodes.Command.ONLINE_LIST, "Have :online list who is online by name."),
        new(
            PermissionNodes.Command.MAINTENANCE,
            "Use :maintenance to put the hotel into maintenance, or end it."
        ),
        new(
            PermissionNodes.Command.SHUTDOWN,
            "Use :shutdown to close the hotel down after a countdown."
        ),
        new(
            PermissionNodes.Command.RELOAD,
            "Use :refresh to re-read the catalog, texts, furniture and the like from the database."
        ),
        new(
            PermissionNodes.Command.ACHIEVEMENTS,
            "Inspect, advance, reconcile and retry achievements without revoking awards."
        ),
        new(
            PermissionNodes.Command.UNLOADROOM,
            "Use :unloadroom to unload this room so it is read from the database again."
        ),
        new(
            PermissionNodes.Command.ROOMKICKALL,
            "Use :roomkickall to clear this room of everyone but its owner and staff."
        ),
        new(PermissionNodes.Command.ROOMMUTE, "Use :roommute to silence this room's visitors."),
        new(
            PermissionNodes.Command.ROOMUNMUTE,
            "Use :roomunmute to let this room's visitors speak again."
        ),
        new(
            PermissionNodes.Command.STARTERROOM,
            "Use :starterroom to offer rooms as new players' starter rooms and take their pictures."
        ),
        new(
            PermissionNodes.Command.NOOBLOBBY,
            "Use :nooblobby (or the panel's room editor) to make rooms lobbies only new users may enter."
        ),
        new(
            PermissionNodes.Command.ROOMEFFECT,
            "Use :roomeffect to rotate, shake, flip or light up this room for everyone in it."
        ),
        new(
            PermissionNodes.Command.WORDQUIZ,
            "Use :wordquiz to ask everyone in this room a thumbs up or down question."
        ),
        new(
            PermissionNodes.Hotel.MAINTENANCE_BYPASS,
            "Log in, and stay logged in, while the hotel is in maintenance."
        ),
        new(
            PermissionNodes.Chat.FURNI_CHOOSER,
            "Use the :furni chooser in any room.",
            SecurityLevelType.Partner
        ),
        new(
            PermissionNodes.Chat.STYLE_STAFF,
            "Speak with staff chat bubbles.",
            SecurityLevelType.Employee
        ),
        new(
            PermissionNodes.Chat.FLOOD_BYPASS,
            "Chat and run commands without the room's flood limit."
        ),
        new(
            PermissionNodes.Chat.WHISPER_VIEW_ANY,
            "See everyone's whispers in the room one is in, and lines wired shows to only some."
        ),
        new(PermissionNodes.Role.AMBASSADOR, "Be an ambassador."),
        new(PermissionNodes.Permissions.MANAGE, "Edit groups and other players' permissions."),
        new(
            PermissionNodes.Permissions.SUPERUSER,
            "Edit any group, player or node, without the weight and held-node limits of permissions.manage.",
            ExplicitOnly: true
        ),
        new(PermissionNodes.Admin.PANEL, "Sign in to the admin panel with a passkey."),
        new(
            PermissionNodes.Admin.PASSKEYS_RESET,
            "Give another player a link to set up or replace their admin panel passkey."
        ),
        new(
            PermissionNodes.Admin.ROOMS_VIEW,
            "Find any room in the admin panel and see its settings, occupants, rights and bans."
        ),
        new(
            PermissionNodes.Admin.PLAYERS_SYSTEM,
            "Mark a player as a system or service account in the admin panel, which keeps them out of the online count, the friend search and the leaderboards."
        ),
        new(
            PermissionNodes.Admin.ROOMS_TRANSFER,
            "Give any room to another player in the admin panel."
        ),
        new(
            PermissionNodes.Admin.ROOMS_IMPORT,
            "Import rooms in the admin panel, from a file or with a plugin that brings them, for any player, with all their furni, bots and pets."
        ),
        new(
            PermissionNodes.Admin.ROOMS_EXPORT,
            "Put any room into a new plugin in the admin panel, its wired included, to share it or build it on another hotel."
        ),
        new(
            PermissionNodes.Admin.PLAYERS_VIEW,
            "Find any player in the admin panel and see their profile, wallet, rooms and sanctions."
        ),
        new(
            PermissionNodes.Admin.CATALOG_VIEW,
            "See the catalog in the admin panel: its pages, offers and prices."
        ),
        new(
            PermissionNodes.Catalog.MANAGE,
            "Change the catalog in the admin panel and publish it to players."
        ),
        new(
            PermissionNodes.Admin.CATALOG_IMPORT,
            "Import Habbo's catalogues from a capture in the admin panel."
        ),
        new(
            PermissionNodes.Admin.REWARD_TRACKS_MANAGE,
            "Manage the reward tracks in the admin panel: tracks, tasks, prizes, premium and dates, and import Habbo's from a capture."
        ),
        new(
            PermissionNodes.Admin.CAMPAIGNS_MANAGE,
            "Manage the campaign calendars in the admin panel: their dates, days and each door's gift."
        ),
        new(
            PermissionNodes.Admin.GAMEDATA_VIEW,
            "See the hotel's gamedata in the admin panel: Habbo's releases, pending updates, the client's files and their history."
        ),
        new(
            PermissionNodes.Gamedata.MANAGE,
            "Change the hotel's gamedata in the admin panel: import Habbo's updates, edit furniture, rebuild the client's files and roll back."
        ),
        new(
            PermissionNodes.Appearance.THEMES_PREVIEW,
            "Draw the hotel with any theme in development: choose one in the client's settings, or open the panel's Preview as link."
        ),
        new(
            PermissionNodes.Admin.SETTINGS_VIEW,
            "See the server's settings in the admin panel: each value, where it comes from and what waits on a restart. Secrets are never shown."
        ),
        new(
            PermissionNodes.Admin.SERVER_RESTART,
            "Restart the server from the admin panel after a countdown players are warned of, so settings waiting on a restart apply. The host must start the process again."
        ),
        new(
            PermissionNodes.Admin.SERVER_UPDATE,
            "Update the hotel in the admin panel: the server, the panel and the website. Players are warned before it restarts.",
            ExplicitOnly: true
        ),
        new(
            PermissionNodes.Admin.DATABASE_BACKUP,
            "Build a backup of the database's tables in the admin panel and download it as SQL. It holds everything in them, private messages and secrets included. Also frees up the space deleted rows still take.",
            ExplicitOnly: true
        ),
        new(
            PermissionNodes.Settings.MANAGE,
            "Change the server's settings in the admin panel: override appsettings.json, replace a secret, and put a setting back."
        ),
        new(
            PermissionNodes.Admin.CONTENT_VIEW,
            "See the game's content in the admin panel: achievements, badges, navigator categories, groups, pets and bots."
        ),
        new(
            PermissionNodes.Content.MANAGE,
            "Change the game's content in the admin panel: publish achievements, give and take badges, edit navigator categories, fix and remove groups, edit pet breeds, pet speech and bots."
        ),
        new(
            PermissionNodes.Admin.PLUGINS_VIEW,
            "See the server's plugins in the admin panel: whether each loaded, and what it added."
        ),
        new(
            PermissionNodes.Admin.PLUGINS_MANAGE,
            "Reload, rescan and turn the server's plugins off or on in the admin panel."
        ),
        new(
            PermissionNodes.Admin.PLUGINS_INSTALL,
            "Install a plugin package from the admin panel, when the server allows it. A package is server code.",
            ExplicitOnly: true
        ),
        new(
            PermissionNodes.Admin.PLUGINS_UNINSTALL,
            "Uninstall a plugin from the admin panel, and delete its tables, settings and grants if asked. Deleted data can't be brought back.",
            ExplicitOnly: true
        ),
        new(
            PermissionNodes.Admin.CLIENT_REPOSITORY,
            "Set the git repository and branch the server builds the client from in the admin panel. Building it runs that repository's code on the server.",
            ExplicitOnly: true
        ),
        new(
            PermissionNodes.Figure.ANY,
            "Wear any clothing and colour, whatever the figure data says of club, sale or selection."
        ),
        new(
            PermissionNodes.Club.HABBO_CLUB_UNLIMITED,
            "Be a Habbo Club member for as long as this is held, without buying it."
        ),
        new(
            PermissionNodes.Club.BUILDERS_CLUB_UNLIMITED,
            "Be a Builders Club member, at the highest furni limit, for as long as this is held, without buying it."
        ),
        new(PermissionNodes.Admin.PLAYERS_CREATE, "Create new players in the admin panel."),
        new(
            PermissionNodes.Admin.TICKETS_ISSUE,
            "Issue a player a login ticket in the admin panel, for players whose every permission they hold too."
        ),
        new(
            PermissionNodes.Admin.ACCOUNTS_MANAGE,
            "Unlink a player's Discord account and end their public site sign-ins, for players whose every permission they hold too."
        ),
        new(
            PermissionNodes.Admin.WELCOME_MESSAGE_MANAGE,
            "See and change the welcome message every player is shown when they log in, in the admin panel."
        ),
        new(
            PermissionNodes.Admin.COMMAND_LOG_VIEW,
            "Read the command log in the admin panel: who ran what, where from, and how it went."
        ),
        new(
            PermissionNodes.Admin.CHATLOG_VIEW,
            "Read the room chat log in the admin panel: what players said in rooms, whispers included."
        ),
        new(
            PermissionNodes.Admin.MESSAGES_VIEW,
            "Read players' private messages in the admin panel: what friends sent each other in the messenger."
        ),
        new(
            PermissionNodes.Admin.TELEMETRY_VIEW,
            "See client health and usage in the admin panel: frame rates, latency, chat lag, login times and the events clients log."
        ),
        new(
            PermissionNodes.Admin.PERMISSIONS_VIEW,
            "See groups, players' permissions and the permission log in the admin panel."
        ),
        new(PermissionNodes.Perk.CAMERA, "Use the camera.", Perk: PlayerPerkFlags.Camera),
        new(
            PermissionNodes.Perk.MOUSE_ZOOM,
            "Zoom the room with the mouse wheel.",
            Perk: PlayerPerkFlags.MouseZoom
        ),
        new(
            PermissionNodes.Perk.CITIZEN,
            "Be shown the helper talent track rather than citizenship.",
            Perk: PlayerPerkFlags.Citizen
        ),
        new(
            PermissionNodes.Perk.NAVIGATOR_THUMBNAIL_CAMERA,
            "Take room thumbnails and see thumbnail views in the navigator.",
            Perk: PlayerPerkFlags.NavigatorRoomThumbnailCamera
        ),
        new(
            PermissionNodes.Perk.NAVIGATOR_PHASE_ONE,
            "Run the phase-one 2014 navigator.",
            Perk: PlayerPerkFlags.NavigatorPhaseOne2014
        ),
        new(
            PermissionNodes.Perk.NAVIGATOR_PHASE_TWO,
            "Run the phase-two 2014 navigator.",
            Perk: PlayerPerkFlags.NavigatorPhaseTwo2014
        ),
        new(
            PermissionNodes.Perk.GUIDE_TOOL,
            "Go on duty with the guide tool.",
            Perk: PlayerPerkFlags.UseGuideTool,
            PerkRefusal: "requirement.unfulfilled.helper_level_4"
        ),
        new(
            PermissionNodes.Perk.JUDGE_CHAT_REVIEWS,
            "Take chat review duty in the guide tool.",
            Perk: PlayerPerkFlags.JudgeChatReviews,
            PerkRefusal: "requirement.unfulfilled.helper_level_6"
        ),
        new(
            PermissionNodes.Perk.CALL_ON_HELPERS,
            "Call on helpers.",
            Perk: PlayerPerkFlags.CallOnHelpers
        ),
        new(
            PermissionNodes.Perk.VOTE_IN_COMPETITIONS,
            "Vote in competitions.",
            Perk: PlayerPerkFlags.VoteInCompetitions,
            PerkRefusal: "requirement.unfulfilled.helper_level_2"
        ),
        new(
            PermissionNodes.Perk.HABBO_CLUB_OFFER_BETA,
            "See the Habbo Club offer beta.",
            Perk: PlayerPerkFlags.HabboClubOfferBeta
        ),
        new(
            PermissionNodes.Perk.NO_VIDEO_OFFERS,
            "Not be shown video offers.",
            SecurityLevelType.Celebrity
        ),
    ];

    public IEnumerable<PermissionMetaDefinition> MetaKeys { get; } =
    [
        new(
            PermissionMetaKeys.Client.SECURITY_LEVEL,
            "A minimum security level sent to the client, over the one the player's nodes give.",
            PermissionMetaSelectionType.HighestNumber
        ),
        new(
            PermissionMetaKeys.Limit.FRIENDS,
            "Friends the player may have, in place of the hotel's default.",
            PermissionMetaSelectionType.HighestNumber
        ),
        new(
            PermissionMetaKeys.Limit.ROOMS,
            "Rooms the player may own, in place of the hotel's default.",
            PermissionMetaSelectionType.HighestNumber
        ),
        new(
            PermissionMetaKeys.Limit.FAVOURITE_ROOMS,
            "Favourite rooms the player may keep, in place of the hotel's default.",
            PermissionMetaSelectionType.HighestNumber
        ),
    ];
}

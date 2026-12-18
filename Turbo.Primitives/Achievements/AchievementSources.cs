namespace Turbo.Primitives.Achievements;

/// <summary>Version-one authoritative hotel facts. No packet can submit these.</summary>
public static class AchievementSources
{
    public const string ONLINE = "presence.online";
    public const string LOGIN = "identity.login";
    public const string ACCOUNT_AGE = "identity.account-age";
    public const string FIGURE = "identity.figure-change";
    public const string MOTTO = "identity.motto-change";

    /// <summary>A badge put on (into a slot), its value the badge code. One fact per badge.</summary>
    public const string BADGE_WORN = "identity.badge-worn";
    public const string HC = "membership.eligible-seconds";
    public const string PURCHASED_HC = "membership.purchased-days";
    public const string VISIT = "explore.admitted-room";
    public const string FURNITURE = "explore.furniture-use";
    public const string RESPECT_GIVEN = "social.respect-given";
    public const string RESPECT_RECEIVED = "social.respect-received";
    public const string PETS = "pets.owned";
    public const string NUTRITION = "pets.nutrition-supplied";
    public const string PET_LEVEL = "pets.level-increase";
    public const string PET_RESPECT_GIVEN = "pets.respect-given";
    public const string PET_RESPECT_RECEIVED = "pets.respect-received";
    public const string FLOOR_HEIGHTS = "builder.floor-heights";
    public const string ROOM_RANK = "builder.room-rank";

    /// <summary>
    /// A hit on a crackable furni, its value the achievement it counts towards (Sulake's
    /// <c>incrementalHitAchievementName</c>, lower case). One fact per hit.
    /// </summary>
    public const string CRACKABLE_HIT = "crackables.hit";

    /// <summary>
    /// The hit that cracked a crackable furni, its value the achievement it counts towards
    /// (<c>finalHitAchievementName</c>, lower case) and its amount <c>finalHitAchievementCount</c>.
    /// </summary>
    public const string CRACKABLE_CRACKED = "crackables.cracked";

    /// <summary>
    /// An item made on a crafting table, its value the achievement it counts towards, lower case:
    /// <c>atcg</c> for a listed recipe, <c>atcgsecret</c> for a secret one, and the recipe's own
    /// when it names one. One fact per achievement per craft.
    /// </summary>
    public const string CRAFTING_CRAFTED = "crafting.crafted";

    /// <summary>
    /// The Battle Banzai tiles a player locked for their team in a game, counted when it ended,
    /// its value the achievement they count towards (<c>battleballtileslocked</c>).
    /// </summary>
    public const string BATTLEBALL_TILE_LOCKED = "games.battleball-tile-locked";

    /// <summary>
    /// Points a room game hands a player when it ends, its value the achievement they count
    /// towards (<c>battleballplayer</c>, <c>battleballwinner</c>, <c>gameplayerexperience</c>,
    /// and <c>gameauthorexperience</c> for the room's owner).
    /// </summary>
    public const string ROOM_GAME_POINTS = "games.room-game-points";

    /// <summary>
    /// Something done in a room game, counted as it happens, its value the achievement it counts
    /// towards: a football kicked into a goal (<c>footballgoalscored</c>, and
    /// <c>footballgoalscoredinroom</c> for the room's owner), a Habbo frozen in Freeze
    /// (<c>esa</c>), a Freeze power-up taken (<c>freezepowerup</c>), a tag taken while ice skating
    /// (<c>tagb</c>) and the minutes skated (<c>tagc</c>, <c>rbtagc</c>).
    /// </summary>
    public const string ROOM_GAME_ACTION = "games.room-game-action";

    /// <summary>
    /// The tiles of a tag game's field in a room, for its owner, its value the achievement they
    /// count towards (<c>taga</c> ice, <c>rbtaga</c> roller rink, <c>rbbunnytag</c> bunny run) and
    /// its amount how many the room has: the most a room of theirs ever had is what counts.
    /// </summary>
    public const string ROOM_GAME_FURNI = "games.room-game-furni";

    /// <summary>
    /// A placeholder for achievements nothing records facts for yet, such as the Habbo ones the
    /// hotel has no gameplay for. A definition on it can be listed or archived but never enabled;
    /// until it is moved to a source something records, no player can progress it.
    /// </summary>
    public const string UNHOOKED = "catalog.unhooked";
}

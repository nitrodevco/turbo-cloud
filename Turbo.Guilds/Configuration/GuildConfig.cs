namespace Turbo.Guilds.Configuration;

/// <summary>
/// What the hotel decides about groups. Every limit the client shows a message for is here
/// rather than in a grain, because the message the player reads is the hotel's to set: the
/// client's texts name 50 and 400 memberships and 100 owned groups, so a hotel that moves these
/// should move its texts with them.
/// </summary>
public class GuildConfig
{
    public const string SECTION_NAME = "Turbo:Guilds";

    /// <summary>What creating a group costs, sent to the client before it commits.</summary>
    public int CreationCostInCredits { get; init; } = 10;

    /// <summary>
    /// The badge the creation wizard opens on, three numbers per layer (part, colour, cell) in
    /// layer order, base first: the order GuildCreationInfo carries them. Habbo's, identical in
    /// every recorded GuildCreationInfo (official client capture 2026-10-13, 4 of 4): base 10 in
    /// colour 3 centred, symbols 25/17 in cell 5, 25/17 in cell 3, 29/11 in cell 4, and an empty
    /// layer. A layer whose part or colour this hotel does not have is left empty; without a
    /// usable base the first base part in the first colour, centred, is used.
    /// </summary>
    public string DefaultBadgeLayers { get; init; } = "10,3,4,25,17,5,25,17,3,29,11,4,0,0,0";

    /// <summary>The editor stops typing here; the server clamps rather than refusing.</summary>
    public int NameMaxLength { get; init; } = 30;
    public int DescriptionMaxLength { get; init; } = 255;

    /// <summary>Groups one player may belong to without a Habbo Club membership.</summary>
    public int MembershipsMax { get; init; } = 50;

    /// <summary>Groups a Habbo Club member may belong to.</summary>
    public int MembershipsMaxWithClub { get; init; } = 400;

    /// <summary>Groups one player may own.</summary>
    public int OwnedGuildsMax { get; init; } = 100;

    /// <summary>Members a <c>Regular</c> group takes before it is full.</summary>
    public int RegularGuildMembersMax { get; init; } = 5000;

    /// <summary>
    /// The member limit the group details packet ends with. Habbo sends 50000 for every group,
    /// whatever its type (official client capture 2026-10-13: 13 samples, 9 groups), the figure
    /// its texts give as the most a group can have (<c>group.join.fail.0</c>). The client does
    /// not read it, and nothing here enforces it: <see cref="RegularGuildMembersMax"/> does.
    /// </summary>
    public int DetailsMemberLimit { get; init; } = 50000;

    /// <summary>
    /// Whether creating a group needs a Habbo Club membership. Habbo refuses one to a player
    /// without it (official client capture 2026-10-17: GuildEditFailed reason 2, nothing created
    /// or spent); a hotel can turn it off.
    /// </summary>
    public bool CreationRequiresClub { get; init; } = true;

    /// <summary>
    /// Rows per page of the member window. The server tells the client its own page size, so
    /// this is the only place it is decided.
    /// </summary>
    public int MembersPageSize { get; init; } = 14;

    /// <summary>Mirrors the client's <c>group.deletion.enabled</c>.</summary>
    public bool DeletionEnabled { get; init; } = true;

    /// <summary>
    /// A group larger than this cannot be deleted. Mirrors the client's
    /// <c>group.deletion.maximum.members</c>, which only greys out the button.
    /// </summary>
    public int DeletionMaxMembers { get; init; } = 500;

    /// <summary>
    /// Mirrors the client's <c>group.blocking.enabled</c>. Off by default, as on Habbo: the
    /// official external_variables (2026-10-12) leave the key out, so the client hides the block
    /// action (GuildMembersWindowCtrl.as:347) and a kick only removes.
    /// </summary>
    public bool BlockingEnabled { get; init; }

    /// <summary>
    /// Guild base rooms the navigator's hottest-groups search returns: 60 in Habbo's
    /// (official client capture 2026-10-13, the <c>groups</c> search).
    /// </summary>
    public int GuildBaseSearchResultLimit { get; init; } = 60;

    /// <summary>Groups a name search returns.</summary>
    public int NameSearchResultLimit { get; init; } = 50;

    /// <summary>
    /// How often the directory re-reads every group from the database. Changes made through the
    /// group grains reach it at once; this is what catches a row edited behind the server's
    /// back, and what a silo starting mid-life rebuilds from.
    /// </summary>
    public int DirectoryRefreshMs { get; init; } = 300000;

    /// <summary>
    /// How often a group with members in its chat checks that each is still online, dropping
    /// any whose session ended without leaving (a crashed silo). Each join, and each check that
    /// leaves someone listening, pins the group for two of these while anyone listens.
    /// </summary>
    public int ChatListenerCheckMs { get; init; } = 300000;

    /// <summary>
    /// Most rows of a forum list, thread list or message page sent at once; the client asks for
    /// 20 (AS3 GroupForumController).
    /// </summary>
    public int ForumPageSize { get; init; } = 20;

    /// <summary>
    /// Shortest time between two posts by one player in one forum; the client waits 30 seconds
    /// itself (AS3 ComposeMessageView, groupforum.compose.post_cooldown).
    /// </summary>
    public int ForumPostCooldownMs { get; init; } = 30000;

    /// <summary>
    /// Shortest subject and message: the client refuses 10 characters or fewer
    /// (ComposeMessageView, groupforum.compose.subject_too_short / message_too_short).
    /// </summary>
    public int ForumSubjectMinLength { get; init; } = 11;

    public int ForumMessageMinLength { get; init; } = 11;

    /// <summary>
    /// The window the Most Active and Most Viewed lists count over: "in last 7 days"
    /// (groupforum.view.forums_description.0 / .1).
    /// </summary>
    public int ForumActivityDays { get; init; } = 7;

    /// <summary>
    /// Group invitations one player may send in <see cref="InvitationSendWindowMs"/>, over all
    /// their groups; past it they are told too many were sent. The client has no figure of its own.
    /// </summary>
    public int InvitationsMaxPerWindow { get; init; } = 50;

    public int InvitationSendWindowMs { get; init; } = 600000;

    /// <summary>
    /// Open invitations one player may have; further ones are refused as too many sent. A player
    /// who answers none would otherwise collect them without end.
    /// </summary>
    public int OpenInvitationsMax { get; init; } = 100;

    /// <summary>
    /// Invitations wired may send one player in a minute: 10, as the client explains the refusal
    /// (<c>wiredmenu.error_info.9</c>).
    /// </summary>
    public int WiredInvitationsMaxPerMinute { get; init; } = 10;

    /// <summary>
    /// Most rows of a page of the groups window. The client asks for 100 and takes no other size.
    /// </summary>
    public int OverviewPageSizeMax { get; init; } = 100;

    /// <summary>Most groups the groups window's Trending and New lists hold.</summary>
    public int DiscoverListMax { get; init; } = 100;

    /// <summary>How far back a join counts towards a trending group.</summary>
    public int TrendingDays { get; init; } = 7;
}

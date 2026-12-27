namespace Turbo.Primitives.Guilds.Enums;

/// <summary>
/// Who may decorate the group's homeroom, as the editor's member rights checkbox numbers it: ticked
/// it sends 0 (the client's <c>RIGHTS_MEMBERS</c>), unticked 1 (<c>onMembersHaveRights</c> in
/// habbo-js <c>groups/ObfClass_W1f.js</c>). The client knows no other value.
///
/// The group details packet reduces this to one <c>membersCanDecorate</c> boolean, which only
/// draws an icon. Nothing is enforced client-side: <c>RoomSecurityModule</c> is where this
/// becomes a controller level.
/// </summary>
public enum GuildRightsLevel
{
    /// <summary>Every member.</summary>
    Members = 0,

    /// <summary>The owner and the group's admins.</summary>
    Admins = 1,
}

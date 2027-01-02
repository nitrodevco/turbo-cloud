using FluentAssertions;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Snapshots;
using Xunit;

namespace Turbo.Tests.Players;

/// <summary>
/// Who may speak with a chat bubble, by the flags of the panel's chat bubble editor. The client's
/// style picker offers by the same rule (nitro-react's <c>test/chat/chatStyleAccess.test.ts</c>
/// holds the same cases), so a bubble picked is the bubble said. "Staff may pick it anyway" was the
/// picker's alone: staff without the club picked a club bubble and spoke in the normal one.
/// </summary>
public sealed class ChatStyleAccessTests
{
    private static readonly ChatStyleSnapshot EVERYONES = new()
    {
        ClientStyleId = 60,
        ClubOnly = false,
        AmbassadorOnly = false,
        StaffOnly = false,
        Purchasable = false,
        System = false,
        StaffOverrideable = false,
    };

    [Fact]
    public void A_style_without_a_flag_is_everyones() => May(EVERYONES).Should().BeTrue();

    [Fact]
    public void Each_flag_asks_for_its_own()
    {
        var club = EVERYONES with { ClubOnly = true };
        var ambassadors = EVERYONES with { AmbassadorOnly = true };
        var staff = EVERYONES with { StaffOnly = true };
        var owners = EVERYONES with { Purchasable = true };

        May(club).Should().BeFalse();
        May(club, hasClub: true).Should().BeTrue();
        May(club, isStaff: true).Should().BeFalse("staff may not pick it anyway");

        May(ambassadors).Should().BeFalse();
        May(ambassadors, isAmbassador: true).Should().BeTrue();
        May(ambassadors, isStaff: true).Should().BeTrue();

        May(staff, hasClub: true, isAmbassador: true).Should().BeFalse();
        May(staff, isStaff: true).Should().BeTrue();

        May(owners, hasClub: true, isAmbassador: true, isStaff: true).Should().BeFalse();
        May(owners, ownsStyle: true).Should().BeTrue();
    }

    [Fact]
    public void Flags_together_all_have_to_be_met()
    {
        var clubOwners = EVERYONES with { ClubOnly = true, Purchasable = true };

        May(clubOwners, hasClub: true).Should().BeFalse();
        May(clubOwners, ownsStyle: true).Should().BeFalse();
        May(clubOwners, hasClub: true, ownsStyle: true).Should().BeTrue();
    }

    [Fact]
    public void Staff_may_pick_it_anyway_passes_club_but_not_ownership()
    {
        var club = EVERYONES with { ClubOnly = true, StaffOverrideable = true };
        var clubOwners = club with { Purchasable = true };

        May(club, isStaff: true).Should().BeTrue();
        May(club).Should().BeFalse("it is for staff alone");

        May(clubOwners, isStaff: true).Should().BeFalse();
        May(clubOwners, isStaff: true, ownsStyle: true).Should().BeTrue();
    }

    [Fact]
    public void A_system_style_is_nobodys() =>
        May(
                EVERYONES with
                {
                    System = true,
                    StaffOverrideable = true,
                },
                hasClub: true,
                isAmbassador: true,
                isStaff: true,
                ownsStyle: true
            )
            .Should()
            .BeFalse();

    private static bool May(
        ChatStyleSnapshot style,
        bool hasClub = false,
        bool isAmbassador = false,
        bool isStaff = false,
        bool ownsStyle = false
    ) => ChatStyles.CanSpeakWith(style, hasClub, isAmbassador, isStaff, ownsStyle);
}

using FluentAssertions;
using Turbo.Primitives.Messages.Outgoing.Room.Session;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The room configuration flags as Habbo sends them: four the client reads (_-B4.as:50-65,
/// WIN63-202610131318), a fifth it does not, zero in all 15 official samples (official client
/// capture 2026-10-12/13, own room and group room), and since client build 140 a sixth that says
/// photos may not be taken.
/// </summary>
public sealed class ConfigurationItemStatesPacketTests
{
    [Fact]
    public void The_photo_flag_follows_a_fifth_zero_byte()
    {
        var packet = PacketHarness.Encode(
            new ConfigurationItemStatesMessageComposer
            {
                IsHanditemControlBlocked = true,
                ChooserDisabled = false,
                FreeFurniMovementsEnabled = true,
                InvisibleFurni = true,
                PhotosDisabled = true,
            }
        );

        packet.PopBoolean().Should().BeTrue();
        packet.PopBoolean().Should().BeFalse();
        packet.PopBoolean().Should().BeTrue();
        packet.PopBoolean().Should().BeTrue();
        packet.PopByte().Should().Be(0);
        packet.PopBoolean().Should().BeTrue();
        packet.Remaining.Should().Be(0);
    }
}

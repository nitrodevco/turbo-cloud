using FluentAssertions;
using Orleans;
using Turbo.Database.Entities.Players;
using Turbo.Players.Grains.Settings;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Grains.Settings;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Players;

/// <summary>
/// A player's settings are written when the grain flushes and read back when it next activates.
/// A player who has never changed anything has no row, so the first change creates it.
/// </summary>
public sealed class PlayerSettingsPersistenceTests : IDisposable
{
    private const int PLAYER = 1;

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public PlayerSettingsPersistenceTests() =>
        _db.Insert(
            new PlayerEntity
            {
                Id = PLAYER,
                Name = "player",
                Figure = "hd-180-1",
                Gender = AvatarGenderType.Male,
                PlayerStatus = PlayerStatusType.Offline,
            }
        );

    public void Dispose() => _db.Dispose();

    /// <summary>
    /// Muting is 0, the CLR default of a volume, and a 0 left out of the insert that creates the
    /// row was stored as the column's default of 100: the sound was back on at the next login.
    /// </summary>
    [Fact]
    public async Task Volumes_muted_as_the_first_change_stay_muted_at_the_next_login()
    {
        var first = await SettingsAsync();
        await first.SetSoundSettingsAsync(0, 0, 0, 0, Ct);
        await ((Grain)first).OnDeactivateAsync(new(DeactivationReasonCode.None, ""), Ct);

        var settings = await (await SettingsAsync()).GetSettingsAsync(Ct);

        (settings.GenericVolume, settings.FurniVolume, settings.TraxVolume, settings.WiredVolume)
            .Should()
            .Be((0, 0, 0, 0));
    }

    [Fact]
    public async Task The_keyboard_the_invitation_mode_and_the_wired_volume_are_kept()
    {
        var first = await SettingsAsync();
        await first.SetKeyboardLayoutAsync(KeyboardLayoutType.Azerty, Ct);
        (await first.SetGroupInvitationModeAsync(GuildInvitationModeType.Nobody, Ct))
            .Should()
            .BeTrue();
        await first.SetSoundSettingsAsync(1, 2, 3, 4, Ct);

        // What no client sends changes nothing, and an older one's volumes leave wired's alone.
        await first.SetKeyboardLayoutAsync((KeyboardLayoutType)3, Ct);
        (await first.SetGroupInvitationModeAsync((GuildInvitationModeType)3, Ct))
            .Should()
            .BeFalse();
        await first.SetSoundSettingsAsync(5, 5, 5, 101, Ct);
        await first.SetSoundSettingsAsync(1, 2, 6, null, Ct);
        await ((Grain)first).OnDeactivateAsync(new(DeactivationReasonCode.None, ""), Ct);

        var settings = await (await SettingsAsync()).GetSettingsAsync(Ct);

        settings.KeyboardLayout.Should().Be(KeyboardLayoutType.Azerty);
        settings.GroupInvitationMode.Should().Be(GuildInvitationModeType.Nobody);
        (settings.GenericVolume, settings.FurniVolume, settings.TraxVolume, settings.WiredVolume)
            .Should()
            .Be((1, 2, 6, 4));
    }

    private async Task<IPlayerSettingsGrain> SettingsAsync()
    {
        var grain = GrainHarness.Create<PlayerSettingsGrain>(_fakes, _db, PLAYER);
        await ((Grain)grain).OnActivateAsync(Ct);

        return (IPlayerSettingsGrain)grain;
    }
}

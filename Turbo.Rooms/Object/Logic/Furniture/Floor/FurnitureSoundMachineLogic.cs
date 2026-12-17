using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Messages.Outgoing.Sound;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Sound.Snapshots;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// A trax machine (sound machine). This client only plays one: switched on, it asks for the
/// machine's songs and how far into them the room is (<c>GetSoundMachinePlayList</c>) and plays
/// the list round by itself. It has no editor, so nothing can compose a song; the playlist and
/// the clock are the jukebox's. In a room without a jukebox the jukebox packets reach its first
/// sound machine (<c>RoomActionModule.InteractWithMusicPlayerAsync</c>), and its playlist changes
/// are then told the way its client reads them.
/// </summary>
[RoomObjectLogic("sound_machine")]
public class FurnitureSoundMachineLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureJukeboxLogic(stuffDataFactory, ctx)
{
    /// <summary>
    /// A sound machine's client keeps its list of songs itself and never reads the jukebox's
    /// list of disks: a song added at the end is told as that song alone (Flash
    /// <c>SoundMachinePlayListController.onPlayListSongAddedMessage</c> appends it), and any
    /// other change as the whole list again (<c>PlayList</c>).
    /// </summary>
    protected override Task AnnouncePlaylistAsync(
        ImmutableArray<SongDiskSnapshot> previous,
        CancellationToken ct
    ) =>
        AppendedSong(previous) is { } song
            ? _roomGrain.SendComposerToRoomAsync(
                new PlayListSongAddedMessageComposer { Song = song },
                ct
            )
            : _roomGrain.SendComposerToRoomAsync(ComposeSoundMachinePlaylist(), ct);

    /// <summary>
    /// Nothing: the client reads <c>NowPlaying</c> for its jukebox alone
    /// (<c>JukeboxPlayListController</c>), and build 137 plays one beside a sound machine, which
    /// would be told to play the machine's songs.
    /// </summary>
    protected override Task AnnounceNowPlayingAsync(CancellationToken ct) => Task.CompletedTask;
}

using System.Collections.Immutable;
using Turbo.Primitives.Bots.Enums;
using Turbo.Primitives.Bots.Snapshots;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums;

namespace Turbo.Primitives.Rooms.Object.Avatars;

/// <summary>A rentable bot in a room: an avatar its owner configures through bot skills.</summary>
public interface IRoomBot : IRoomAvatar, IRoomFollower
{
    public int BotId { get; }
    public PlayerId OwnerId { get; }
    public string OwnerName { get; }

    /// <summary>The owner was renamed while the bot stands here.</summary>
    public void SetOwnerName(string ownerName);
    public AvatarGenderType Gender { get; }
    public ImmutableArray<BotSkillType> Skills { get; }

    /// <summary>
    /// The commands the hotel put in the bot's menu (a link, a navigator search) besides its
    /// skills, each with the data its button is made of; gone when the room unloads.
    /// </summary>
    public ImmutableArray<BotSkillSnapshot> MenuCommands { get; set; }
    public bool FreeRoam { get; }
    public string ChatText { get; }
    public ImmutableArray<string> ChatLines { get; }
    public bool AutoChat { get; }
    public int ChatDelaySeconds { get; }
    public bool MixSentences { get; }
    public long NextWalkAtMs { get; set; }
    public long NextChatAtMs { get; set; }
    public int NextChatLineIndex { get; set; }

    /// <summary>The furni a "move" order sent the bot to, or -1.</summary>
    public RoomObjectId TargetItemId { get; set; }

    /// <summary>The avatar the bot is taking the hand item it carries to, or -1.</summary>
    public RoomObjectId HandOverObjectId { get; set; }

    /// <summary>
    /// The avatar the bot last arrived beside while following it, or -1 once it walks after it
    /// again: Bot Reached Avatar fires once per arrival.
    /// </summary>
    public RoomObjectId ReachedObjectId { get; set; }

    public void SetName(string name);
    public void SetMotto(string motto);
    public void SetFigure(string figure, AvatarGenderType gender);
    public void SetFreeRoam(bool freeRoam);
    public void SetChatter(string text, bool autoChat, int delaySeconds, bool mixSentences);
    public BotSnapshot GetBotSnapshot();
}

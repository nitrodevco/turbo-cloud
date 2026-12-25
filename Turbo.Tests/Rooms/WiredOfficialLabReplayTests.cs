using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Room.Chat;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Avatar;
using Turbo.Primitives.Rooms.Events.Bot;
using Turbo.Primitives.Rooms.Events.Player;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Avatars.Bot;
using Turbo.Rooms.Object.Avatars.Pet;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// G2 behaviour replay beyond movement: official wired lab sessions made again in ours, and what
/// Habbo answered compared with what ours answers, for selectors, variables and chests.
/// <para>
/// Expected values: Fixtures/official-wired-lab-replay.json, one entry per room entry of a lab
/// session in our own official room (build and recording time on it): the model, the floor furni
/// at entry (wired boxes by class), the users, the saves that configured the boxes before the
/// entry (the last save or editor Open of each), then in time order what the lab sent (saves,
/// clicks, uses, variable reads), what the room put there itself (placements, pickups, hand moves,
/// where users stood) and what Habbo answered: Show Message whispers, box flashes (which boxes
/// ran) and WiredVariablesForObject values of the lab's own variables (by name). It is generated
/// from the recordings, never edited by hand.
/// </para>
/// <para>
/// The session is cut into windows, one per click, use or save. Per window the whispers, the
/// variable values read and whether the save was taken are compared as multisets, so the order
/// inside a tick and a few ms of timing do not count. Box flashes only say which boxes ran (they
/// put the window in an area): a flash's state and batching are their own matter. A window with a send
/// the replay does not make (a walk, a bot, a chest, a chat line) is not compared; the room goes on.
/// A window belongs to an area (selectors, variables, chests) when a box of it ran or was saved in
/// the window, or a variable was read.
/// </para>
/// </summary>
public sealed class WiredOfficialLabReplayTests
{
    private const string FIXTURE = "Rooms.Fixtures.official-wired-lab-replay.json";

    // Stacks built for the purpose in a Habbo room through the QX scripter (sessions "qlab-*"):
    // one probe stack saved again and again, each save a different source or add-on, and the
    // variables of the furni and users it could have reached read after every click.
    private const string STACK_FIXTURE = "Rooms.Fixtures.official-wired-stack-replay.json";
    private const int TICK_MS = 50;
    private const int PULSE_MS = 500;
    private const int PULSE_JITTER_MS = 40;

    private static readonly Lazy<(
        List<JsonElement> Recordings,
        Dictionary<int, JsonElement> Types
    )> Fixture = new(() =>
    {
        var (recordings, types) = RecordedRoom.Load(FIXTURE);
        var (stackRecordings, stackTypes) = RecordedRoom.Load(STACK_FIXTURE);

        foreach (var (sprite, type) in stackTypes)
            types[sprite] = type;

        return ([.. recordings, .. stackRecordings], types);
    });

    private static readonly ConcurrentDictionary<string, Task<Outcome>> Replays = new();

    /// <summary>
    /// How many differences each room entry and area had when the replay was written, every one
    /// listed by the failure message: a fix that removes some lowers its count, a change that adds
    /// one fails. Keyed "session/segment/area".
    /// <para>
    /// Most are the replay's, not the room's: bots are not stood in the room (whispers naming
    /// them, bot boxes), furni carry no public name (furni name text output shows the sprite), and
    /// a window's state can follow an earlier window the replay skipped. The rest are listed per
    /// fixture entry where the wired matrix keeps ours-versus-Habbo differences (r58 golden3).
    /// </para>
    /// </summary>
    private static readonly Dictionary<string, int> KnownDifferences = new()
    {
        // A box moved onto another stack now leaves the one it stood on and joins the other, as
        // in the room: 2 fewer each in wlab6/1 and wlab7/2, 7 each in wlabduo/0 and 3 in the
        // selector windows of wlab10/3.
        // Show Message now reaches a player ten times in five seconds, as on Habbo: 13 fewer in
        // wlab6/1, wlab6/2 and wlab7/2, and both of wlab11/1.
        ["wlab10/1/chest"] = 2,
        ["wlab10/2/chest"] = 18,
        ["wlab10/2/selector"] = 15,
        ["wlab10/3/selector"] = 1,
        ["wlab5/0/selector"] = 10,
        ["wlab5/0/variable"] = 3,
        // A user variable made without a value reads -1 once given, as on Habbo: 3 fewer each.
        ["wlab6/2/selector"] = 9,
        ["wlab6/2/variable"] = 9,
        ["wlab6/3/selector"] = 19,
        ["wlab6/3/variable"] = 19,
        ["wlab7/0/selector"] = 1,
        ["wlab7/0/variable"] = 1,
        ["wlab7/1/chest"] = 12,
        ["wlab7/1/selector"] = 5,
        ["wlab7/2/chest"] = 1,
        ["wlab7/2/selector"] = 22,
        // Add-ons flashing with their stack put 5 more windows here: Kick on the room owner, whom
        // the replay does not make the owner ("Wired kick exception: Room owner" is pinned by
        // WiredUserLabAnswersTests). The room variable saved with two ints, which Habbo took and
        // ours refused, is taken: 1 fewer.
        ["wlab7/2/variable"] = 12,
        // Two-int numbers read whole, as Habbo reads them, and values compared as the packet
        // carries them: 12 fewer variable windows and 1 selector window (Set with 2147483647 and
        // -1, Divide by 1 and 0...).
        ["wlab8/0/selector"] = 11,
        ["wlab8/0/variable"] = 13,
        // 3 more windows from the add-on flashes: furni name output with no public name (#sprite).
        ["wlab8/1/selector"] = 11,
        ["wlab8/1/variable"] = 10,
        ["wlab9/0/selector"] = 32,
        ["wlab9/0/variable"] = 52,
        ["wlabbuy/0/chest"] = 12,
        ["wlabduo/0/chest"] = 12,
        ["wlabduo/0/selector"] = 28,
        ["wlabduo/0/variable"] = 16,
        // A player who joined Freeze during a Banzai game in a room without a Freeze field stayed in
        // the team at the next start; in qlab-ctx33 d10 one was put out of it. Not explained.
        ["qlab-ctx30/0/stack"] = 3,
        // The player was still in a team from the recording before, which the replay cannot know.
        ["qlab-ctx31/0/stack"] = 1,
        ["qlab-ctx36/0/stack"] = 1,
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string> RoomEntries =>
        [.. Fixture.Value.Recordings.Select(Key).Where(k => !IsStackEntry(k))];

    public static TheoryData<string> StackEntries =>
        [.. Fixture.Value.Recordings.Select(Key).Where(IsStackEntry)];

    private static bool IsStackEntry(string entry) => entry.StartsWith("qlab-");

    /// <summary>
    /// Every window of a purpose-built stack recording is compared, whichever boxes flashed in
    /// it: each one is a question put to Habbo's server (a note in the fixture names it).
    /// </summary>
    [Theory]
    [MemberData(nameof(StackEntries))]
    public Task Stacks_do_what_Habbo_does(string entry) => CompareAsync(entry, null);

    [Theory]
    [MemberData(nameof(RoomEntries))]
    public Task Selectors_pick_what_Habbo_picks(string entry) => CompareAsync(entry, "selector");

    [Theory]
    [MemberData(nameof(RoomEntries))]
    public Task Variables_hold_what_Habbo_holds(string entry) => CompareAsync(entry, "variable");

    [Theory]
    [MemberData(nameof(RoomEntries))]
    public Task Chests_and_transactions_answer_as_Habbo_does(string entry) =>
        CompareAsync(entry, "chest");

    private static async Task CompareAsync(string entry, string? area)
    {
        // One replay per room entry for the three areas (xUnit runs a class's cases one at a time).
        var outcome = await Replays.GetOrAdd(entry, ReplayAsync);
        var windows = outcome.Windows.Where(w => area is null || w.Areas.Contains(area)).ToList();
        var diffs = windows.Where(w => !w.Skipped).SelectMany(w => w.Diffs).ToList();

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{entry} {area}: {windows.Count} windows, {windows.Count(w => w.Skipped)} not compared (a send the replay does not make), {windows.Where(w => !w.Skipped).Sum(w => w.OfficialCount)} official outcomes compared, {diffs.Count} differences"
        );
        diffs
            .Should()
            .HaveCount(
                KnownDifferences.GetValueOrDefault($"{entry}/{area ?? "stack"}"),
                string.Join(Environment.NewLine, diffs)
            );
    }

    private sealed record Outcome(List<Window> Windows);

    /// <summary>What happened from one click, use or save to the next, official and ours.</summary>
    private sealed class Window(long at)
    {
        public long At { get; } = at;
        public HashSet<string> Areas { get; } = [];
        public bool Skipped { get; set; }
        public string Note { get; set; } = "";
        public List<string> Official { get; } = [];
        public List<string> Ours { get; } = [];
        public List<string> Diffs { get; } = [];

        public int OfficialCount => Official.Count;

        public void Compare()
        {
            foreach (
                var kind in Official
                    .Concat(Ours)
                    .Select(x => x[..x.IndexOf(' ')])
                    .Distinct()
                    .Order()
            )
            {
                var o = Official.Where(x => x.StartsWith(kind + " ")).Order().ToList();
                var u = Ours.Where(x => x.StartsWith(kind + " ")).Order().ToList();

                if (!o.SequenceEqual(u))
                    Diffs.Add(
                        $"t={At} {Note} {kind}: official [{string.Join(", ", o.Select(x => x[(kind.Length + 1)..]))}], ours [{string.Join(", ", u.Select(x => x[(kind.Length + 1)..]))}]"
                    );
            }
        }
    }

    private static async Task<Outcome> ReplayAsync(string entry)
    {
        var json = Fixture.Value.Recordings.First(r => Key(r) == entry);
        var recorded = new RecordedRoom(
            json,
            Fixture.Value.Types,
            liveBoxes: true,
            boxHeights: IsStackEntry(entry)
        );
        var room = recorded.Room;
        var wired = room.Harness.Module<RoomWiredSystem>();
        var replay = new Replay(recorded, wired, json);

        await replay.RunAsync();

        return new Outcome(replay.Windows);
    }

    private sealed class Replay(RecordedRoom recorded, RoomWiredSystem wired, JsonElement json)
    {
        private readonly WiredRoom _room = recorded.Room;
        private readonly Dictionary<int, string> _classOf = [];
        private int _self = -1;
        private int _whispersSeen;
        private int _flashesSeen;
        private long _t;
        private int? _pulseOffset;
        private bool _tickDue;
        private string _note = "";
        private string _holder = "";

        // A Habbo's steps are the recording's to make while it walks; outside a walk, where a
        // Habbo is put (carried, teleported) is ours to do and is read back as a variable.
        private bool _walking;

        // The plain furni a stack recording placed (its "furni"): where Habbo has each and in
        // which state, what ours had at the last window's end, and the furni either side touched
        // in this window.
        private readonly HashSet<int> _furniCompared = json.TryGetProperty("furni", out var placed)
            ? [.. placed.EnumerateArray().Select(f => f.GetInt32())]
            : [];
        private readonly Dictionary<int, string> _officialFurni = [];
        private Dictionary<int, string> _oursFurni = [];
        private readonly HashSet<int> _touched = [];

        // Habbo's own variables the recording read beside the lab's ("@team.color"...).
        private readonly HashSet<string> _internal = json.TryGetProperty("internal", out var names)
            ? [.. names.EnumerateArray().Select(n => n.GetString()!)]
            : [];

        public List<Window> Windows { get; } = [new Window(0)];

        private Window Current => Windows[^1];

        public async Task RunAsync()
        {
            UseHabbosOwnVariables();

            foreach (var item in json.GetProperty("items").EnumerateArray())
                _classOf[item[0].GetInt32()] = Fixture
                    .Value.Types[item[1].GetInt32()][0]
                    .GetString()!;

            if (json.TryGetProperty("self", out var self) && self.ValueKind == JsonValueKind.Number)
                _self = self.GetInt32();

            foreach (var user in json.GetProperty("users").EnumerateArray())
                Enter(
                    user[0].GetInt32(),
                    user[1].GetInt32(),
                    user[2].GetInt32(),
                    user[4].GetString()!
                );

            if (json.TryGetProperty("bots", out var bots))
                foreach (var bot in bots.EnumerateArray())
                    AddBot(
                        bot[0].GetInt32(),
                        bot[1].GetInt32(),
                        bot[2].GetInt32(),
                        bot[4].GetString()!
                    );

            // Where the recording's clock stood on the room's half-second pulses, when the
            // recording shows it (an Execution Limit's windows lie on them): the fixture says how
            // far into one it began.
            if (json.TryGetProperty("pulseOffset", out var pulseOffset))
            {
                _pulseOffset = pulseOffset.GetInt32();
                _room.Clock.AdvanceMs(_pulseOffset.Value);
            }

            await StacksChangedAsync(_classOf.Keys.Where(IsBox));

            foreach (var save in json.GetProperty("setup").EnumerateArray())
                await SaveAsync(save, 0);

            foreach (var item in json.GetProperty("items").EnumerateArray())
                if (_furniCompared.Contains(item[0].GetInt32()))
                    _officialFurni[item[0].GetInt32()] = Placed(
                        item[2].GetInt32(),
                        item[3].GetInt32(),
                        item[4].GetDouble(),
                        item[5].GetInt32(),
                        item[7].ValueKind == JsonValueKind.Number ? item[7].GetInt32() : 0
                    );

            TakeOurs();
            _touched.Clear();
            Windows.Clear();
            Windows.Add(new Window(0));

            foreach (var evt in json.GetProperty("events").EnumerateArray())
            {
                var at = evt[0].GetInt64();
                var kind = evt[1].GetString();

                if (kind == "at" && PulseNear(at) is { } pulse && pulse > _t)
                    await StandAtAsync(pulse);
                else
                    await TickToAsync(at);

                switch (kind)
                {
                    case "save":
                    case "refused":
                        NewWindow(at);
                        Current.Areas.Add(Area(_classOf.GetValueOrDefault(evt[3].GetInt32(), "")));
                        Current.Official.Add(
                            $"save {evt[3]}:{(evt[1].GetString() == "save" ? "taken" : "refused")}"
                        );
                        await SaveAsync(evt, 2);
                        break;
                    case "click":
                        NewWindow(at);
                        await _room.Harness.Room.ClickItemByIdAsync(
                            Actor(),
                            evt[2].GetInt32(),
                            param: -1,
                            Ct
                        );
                        break;
                    case "use":
                        NewWindow(at);
                        await _room.Harness.Room.UseItemByIdAsync(
                            Actor(),
                            evt[2].GetInt32(),
                            evt[3].GetInt32(),
                            Ct
                        );
                        break;
                    case "say":
                        NewWindow(at);
                        await SayAsync(evt[2].GetString()!);
                        break;
                    case "walk":
                        // The steps arrive as "at" rows; the walk opens the window they
                        // belong to.
                        NewWindow(at);
                        _walking = true;
                        break;
                    case "note":
                        _note = evt[2].GetString()!;
                        break;
                    case "other":
                        Current.Skipped = true;
                        break;
                    case "set":
                    {
                        var id = evt[2].GetInt32();
                        var known = _room.Harness.State.ItemsById.TryGetValue(id, out var before);
                        var from = known ? _room.Map.ToIdx(before!.X, before.Y) : -1;
                        var to = _room.Map.ToIdx(evt[4].GetInt32(), evt[5].GetInt32());

                        // In a stack recording nothing but wired moves a furni that is there:
                        // the move is Habbo's answer, compared at the window's end.
                        if (_furniCompared.Contains(id) && known)
                        {
                            if (_officialFurni.TryGetValue(id, out var was))
                            {
                                _officialFurni[id] = Placed(
                                    evt[4].GetInt32(),
                                    evt[5].GetInt32(),
                                    evt[6].GetDouble(),
                                    evt[7].GetInt32(),
                                    int.Parse(was[(was.LastIndexOf('s') + 1)..])
                                );
                                _touched.Add(id);
                            }

                            break;
                        }

                        _classOf[id] = Fixture.Value.Types[evt[3].GetInt32()][0].GetString()!;
                        recorded.Set(evt, 2);

                        // A box moved from one stack to another changes both (qlab-ctx21 moves its
                        // Execute In Order box on and off a stack).
                        if (IsBox(id) && known && from != to)
                            await StackChangedAsync(from);
                        if (IsBox(id) && from != to)
                            await StackChangedAsync(to);
                        break;
                    }
                    case "state":
                    {
                        var id = evt[2].GetInt32();

                        if (_officialFurni.TryGetValue(id, out var was))
                        {
                            _officialFurni[id] = $"{was[..was.LastIndexOf('s')]}s{evt[3]}";
                            _touched.Add(id);
                        }

                        break;
                    }
                    case "remove":
                    {
                        var id = evt[2].GetInt32();

                        if (IsBox(id) && _room.Harness.State.ItemsById.TryGetValue(id, out var box))
                        {
                            var idx = _room.Map.ToIdx(box.X, box.Y);

                            recorded.Remove(id);
                            await StackChangedAsync(idx);
                        }
                        else
                        {
                            // A counter picked up ends the game it runs.
                            if (
                                _furniCompared.Contains(id)
                                && _room.Harness.State.ItemsById.TryGetValue(id, out var furni)
                            )
                                await furni.Logic.OnPickupAsync(Actor(), Ct);

                            recorded.Remove(id);
                        }
                        break;
                    }
                    case "user":
                    case "at":
                    {
                        var index = evt[2].GetInt32();

                        if (
                            IsStackEntry(Key(json))
                            && _room.Harness.State.AvatarsByObjectId.TryGetValue(
                                index,
                                out var walker
                            )
                        )
                            await StepAsync(walker, evt[3].GetInt32(), evt[4].GetInt32());
                        else if (_room.Avatars.TryGetValue(index, out var avatar))
                            avatar.SetPosition(evt[3].GetInt32(), evt[4].GetInt32());
                        else
                            Enter(index, evt[3].GetInt32(), evt[4].GetInt32(), evt[6].GetString()!);
                        break;
                    }
                    case "pet":
                        AddPet(
                            evt[2].GetInt32(),
                            evt[3].GetInt32(),
                            evt[4].GetInt32(),
                            evt[6].GetString()!
                        );
                        break;
                    case "clickuser":
                    {
                        NewWindow(at);

                        var actor = Actor();

                        await wired.OnRoomEventAsync(
                            new PlayerClickedAvatarEvent
                            {
                                RoomId = _room.Harness.Room.RoomId,
                                CausedBy = actor,
                                PlayerId = actor.PlayerId,
                                TargetObjectId = evt[2].GetInt32(),
                            },
                            Ct
                        );
                        break;
                    }
                    case "leave":
                        if (
                            _room.Harness.State.AvatarsByObjectId.TryGetValue(
                                evt[2].GetInt32(),
                                out var gone
                            )
                            && gone is RoomPetAvatar
                        )
                        {
                            _room.Map.RemoveAvatar(gone, false);
                            _room.Harness.State.AvatarsByObjectId.Remove(gone.ObjectId);
                            break;
                        }

                        if (_room.Avatars.Remove(evt[2].GetInt32(), out var left))
                            await _room.Harness.Room.RemoveAvatarFromPlayerAsync(
                                ActionContext.CreateForPlayer(left.PlayerId, 1),
                                left.PlayerId,
                                Ct
                            );
                        break;
                    case "whisper":
                        Current.Official.Add($"whisper {evt[3].GetString()}");
                        break;
                    case "flash":
                    {
                        var id = evt[2].GetInt32();

                        Current.Areas.Add(Area(_classOf.GetValueOrDefault(id, "")));
                        break;
                    }
                    case "read":
                        Current.Areas.Add("variable");
                        // A stack recording reads several holders after one click, so there a
                        // value is compared with its holder; the lab's are compared as a set.
                        _holder = IsStackEntry(Key(json))
                            ? $"{HolderName(evt[2].GetInt32(), evt[3].GetInt32())}."
                            : "";
                        Current.Ours.AddRange(
                            (await ValuesAsync(evt[2].GetInt32(), evt[3].GetInt32())).Select(v =>
                                $"value {_holder}{v}"
                            )
                        );
                        break;
                    case "values":
                        foreach (var value in evt[3].EnumerateObject())
                            if (value.Name.StartsWith('='))
                                Current.Official.Add(
                                    $"value {_holder}{value.Name[1..]}={value.Value}"
                                );
                        break;
                }
            }

            // A recording whose pulses are known ends on the last one: its counters count on after.
            await TickToAsync(_pulseOffset is null ? _t + 3_000 : PulseNear(_t) ?? _t);
            NewWindow(_t);
            Windows.RemoveAt(Windows.Count - 1);
        }

        /// <summary>
        /// A user by the alias the fixture gives its account (texts and saves name it so). The
        /// recording is made by the room's owner, whose hand its counters obey.
        /// </summary>
        private void Enter(int index, int x, int y, string alias) =>
            _room.Enter(index, x, y, name: alias, playerId: index == _self ? 1 : null);

        /// <summary>
        /// An avatar is where Habbo said it was. In a recording that walks (its "walks"), the
        /// step is told to the furni as the room tells it: the one it left, then the one it came
        /// to (<c>RoomAvatarModule.NotifyWalkOnAsync</c>).
        /// </summary>
        private async Task StepAsync(IRoomAvatar avatar, int x, int y)
        {
            var from = _room.Map.ToIdx(avatar.X, avatar.Y);
            var to = _room.Map.ToIdx(x, y);

            // Without walks the avatar is set down and the map left as it was, as the lab
            // recordings are replayed.
            if (!json.TryGetProperty("walks", out _))
            {
                avatar.SetPosition(x, y);

                return;
            }

            if (!_walking && _room.Avatars.ContainsKey(avatar.ObjectId))
                return;

            _room.Map.RemoveAvatar(avatar, false);
            avatar.SetPosition(x, y);
            _room.Map.AddAvatar(avatar, false);

            if (from == to)
                return;

            var avatars = _room.Harness.Module<RoomAvatarModule>();

            _room.Map.TryGetHighestFloorItem(from, out var left);
            _room.Map.TryGetHighestFloorItem(to, out var reached);

            if (left == reached)
                return;

            if (left is not null)
                await avatars.NotifyWalkOffAsync(avatar, from, Ct);
            if (reached is not null)
                await avatars.NotifyWalkOnAsync(avatar, to, Ct, from);
        }

        private void AddPet(int index, int x, int y, string name)
        {
            var pet = new RoomPetAvatar
            {
                ObjectId = index,
                PetId = index,
                OwnerId = 1,
                OwnerName = "owner",
                RoomId = _room.Harness.Room.RoomId,
                CreatedAtUtc = DateTime.UtcNow,
            };

            pet.SetName(name);
            pet.SetPosition(x, y);
            _room.Harness.State.AvatarsByObjectId[index] = pet;
            _room.Map.AddAvatar(pet, false);
        }

        private void AddBot(int index, int x, int y, string name)
        {
            var bot = new RoomBotAvatar
            {
                ObjectId = index,
                BotId = index,
                OwnerId = 1,
                OwnerName = "owner",
                RoomId = _room.Harness.Room.RoomId,
                Skills = [],
            };

            bot.SetName(name);
            bot.SetPosition(x, y);
            _room.Harness.State.AvatarsByObjectId[index] = bot;
            _room.Harness.State.Bots.Add(bot);
            _room.Map.AddAvatar(bot, false);
        }

        private ActionContext Actor() =>
            _room.ContextFor(
                _self >= 0 && _room.Avatars.ContainsKey(_self) ? _self : _room.Avatars.Keys.Min()
            );

        private Task SayAsync(string text)
        {
            var actor = Actor();

            return wired.OnRoomEventAsync(
                new PlayerChatEvent
                {
                    RoomId = _room.Harness.Room.RoomId,
                    CausedBy = actor,
                    PlayerId = actor.PlayerId,
                    ObjectId = _self,
                    ChatType = RoomChatType.Chat,
                    StyleId = 0,
                    TrackingId = 0,
                    Gesture = default,
                    Text = text,
                },
                Ct
            );
        }

        /// <summary>A holder as a failure names it: the furni's class and id, or the user's index.</summary>
        private string HolderName(int type, int id) =>
            type == (int)WiredVariableTargetType.Furni
                ? $"{_classOf.GetValueOrDefault(id, "furni")}#{id}"
                : $"{(WiredVariableTargetType)type}#{id}";

        private bool IsBox(int id) => _classOf.GetValueOrDefault(id, "").StartsWith("wf_");

        private static string Placed(int x, int y, double z, int dir, int state) =>
            FormattableString.Invariant($"{x},{y} z{z:0.##} d{dir} s{state}");

        private static readonly Regex PlacedParts = new(
            @"^(-?\d+),(-?\d+) z(\S+) d(\d+) s(-?\d+)$"
        );

        private void NewWindow(long at)
        {
            _walking = false;
            TakeOurs();
            CompareFurni();
            Current.Compare();
            Windows.Add(new Window(at) { Note = _note });
        }

        /// <summary>
        /// Every plain furni Habbo moved or changed the state of in this window, or ours did: where
        /// it is and its state at the window's end, on both sides.
        /// </summary>
        private void CompareFurni()
        {
            if (_furniCompared.Count == 0)
                return;

            var now = _officialFurni
                .Keys.Where(id => _room.Harness.State.ItemsById.ContainsKey(id))
                .ToDictionary(
                    id => id,
                    id =>
                    {
                        var item = _room.FloorItem(id);

                        return Placed(
                            item.X,
                            item.Y,
                            item.Z.Value,
                            (int)item.Rotation,
                            item.Logic.GetState()
                        );
                    }
                );

            foreach (var (id, placed) in now)
                if (_oursFurni.TryGetValue(id, out var before) && before != placed)
                    _touched.Add(id);

            foreach (var id in _touched.Where(now.ContainsKey))
            {
                Current.Official.Add($"furni {_classOf[id]}#{id}={_officialFurni[id]}");
                Current.Ours.Add($"furni {_classOf[id]}#{id}={now[id]}");
            }

            // A window whose answer is a draw is not compared, and ours goes on from where
            // Habbo's draw left the furni.
            if (Current.Skipped)
                foreach (var (id, placed) in now.Where(x => _officialFurni[x.Key] != x.Value))
                {
                    var parts = PlacedParts.Match(_officialFurni[id]).Groups;
                    var item = _room.FloorItem(id);

                    _room.Map.MoveFloorItem(
                        item,
                        _room.Map.ToIdx(int.Parse(parts[1].Value), int.Parse(parts[2].Value)),
                        Altitude.FromValue(
                            double.Parse(parts[3].Value, CultureInfo.InvariantCulture)
                        ),
                        (Rotation)int.Parse(parts[4].Value)
                    );
                    item.Logic.StuffData.SetState(parts[5].Value);
                    now[id] = _officialFurni[id];
                }

            _oursFurni = now;
            _touched.Clear();
        }

        /// <summary>What ours sent since the last look: whispers, and the areas of the boxes it flashed.</summary>
        private void TakeOurs()
        {
            // What a box says to everyone is in the stack recordings as its whispers are.
            var whispers = _room
                .Harness.Fakes.Sent<ChatMessageComposer>()
                .Where(x => x is WhisperMessageComposer || IsStackEntry(Key(json)))
                .ToList();

            foreach (var w in whispers.Skip(_whispersSeen))
                Current.Ours.Add($"whisper {w.Text}");
            _whispersSeen = whispers.Count;

            var flashes = _room
                .Harness.Fakes.SentToRoom<ObjectsDataUpdateMessageComposer>()
                .SelectMany(u => u.StuffDatas.Select(s => (int)s.Item1))
                .Concat(
                    _room
                        .Harness.Fakes.SentToRoom<ObjectDataUpdateMessageComposer>()
                        .Select(u => (int)u.ObjectId)
                )
                .ToList();

            foreach (var id in flashes.Skip(_flashesSeen).Where(IsBox))
            {
                Current.Areas.Add(Area(_classOf[id]));
            }
            _flashesSeen = flashes.Count;
        }

        private async Task TickToAsync(long at)
        {
            if (_t < at && _tickDue)
                await TickAsync();

            while (_t < at)
            {
                Advance(Math.Min(TICK_MS, at - _t));
                await TickAsync();
            }
        }

        private async Task TickAsync()
        {
            _tickDue = false;

            await wired.ProcessWiredAsync(_room.Harness.NowMs(), dormant: false, Ct);
            await _room
                .Harness.Module<RoomTimerSystem>()
                .ProcessTimersAsync(_room.Harness.NowMs(), Ct);
            await wired.RunRaisedEventsAsync(Ct);
        }

        private void Advance(long ms)
        {
            _t += ms;
            _room.Clock.AdvanceMs(ms);
        }

        /// <summary>
        /// Up to a pulse, whose own tick waits for what happens first on it: the room walks its
        /// avatars before its wired and its timers run.
        /// </summary>
        private async Task StandAtAsync(long pulse)
        {
            await TickToAsync(pulse - 1);
            Advance(1);
            _tickDue = true;
        }

        /// <summary>The pulse a row was recorded on, when the recording's pulses are known.</summary>
        private long? PulseNear(long at)
        {
            if (_pulseOffset is not { } offset)
                return null;

            var pulse = (long)Math.Round((at + offset) / (double)PULSE_MS) * PULSE_MS - offset;

            return Math.Abs(pulse - at) <= PULSE_JITTER_MS ? pulse : null;
        }

        private async Task StacksChangedAsync(IEnumerable<int> boxes)
        {
            foreach (
                var idx in boxes
                    .Select(id => _room.Harness.State.ItemsById[id])
                    .Select(b => _room.Map.ToIdx(b.X, b.Y))
                    .Distinct()
            )
                await StackChangedAsync(idx);
        }

        private Task StackChangedAsync(int idx) =>
            wired.OnRoomEventAsync(
                new RoomWiredStackChangedEvent
                {
                    RoomId = 1,
                    CausedBy = ActionContext.CreateForSystem(1),
                    StackIds = [idx],
                },
                Ct
            );

        /// <summary>A save as the lab sent it (<c>[kind, box, ints, string, stuff, definition, furni sources, user sources, variables, type, stuff2]</c> from <paramref name="at"/>).</summary>
        private async Task SaveAsync(JsonElement save, int at)
        {
            var kind = save[at].GetString()!;
            var id = save[at + 1].GetInt32();

            if (!_room.Harness.State.ItemsById.ContainsKey(id))
                return;

            var type = kind switch
            {
                "UpdateTrigger" => typeof(UpdateTriggerMessage),
                "UpdateAction" => typeof(UpdateActionMessage),
                "UpdateCondition" => typeof(UpdateConditionMessage),
                "UpdateSelector" => typeof(UpdateSelectorMessage),
                "UpdateAddon" => typeof(UpdateAddonMessage),
                _ => typeof(UpdateVariableMessage),
            };
            var message = (UpdateWiredMessage)Activator.CreateInstance(type)! with
            {
                Id = id,
                IntParams = [.. save[at + 2].EnumerateArray().Select(x => x.GetInt32())],
                StringParam = save[at + 3].GetString()!,
                StuffIds = [.. save[at + 4].EnumerateArray().Select(x => x.GetInt32())],
                DefinitionSpecifics = [.. save[at + 5].EnumerateArray().Select(Specific)],
                FurniSources =
                [
                    .. save[at + 6]
                        .EnumerateArray()
                        .Select(x =>
                            new[]
                            {
                                WiredFurniSourceTypeExtensions.FromProtocolId(
                                    (WiredSourceType)x.GetInt32()
                                ),
                            }
                        ),
                ],
                PlayerSources =
                [
                    .. save[at + 7]
                        .EnumerateArray()
                        .Select(x =>
                            new[]
                            {
                                WiredPlayerSourceTypeExtensions.FromProtocolId(
                                    (WiredSourceType)x.GetInt32()
                                ),
                            }
                        ),
                ],
                VariableIds =
                [
                    .. save[at + 8].EnumerateArray().Select(x => VariableId(x.GetString()!)),
                ],
                TypeSpecifics = [.. save[at + 9].EnumerateArray().Select(Specific)],
                StuffIds2 = [.. save[at + 10].EnumerateArray().Select(x => x.GetInt32())],
            };

            var result = await _room.Harness.Room.ApplyWiredUpdateAsync(
                ActionContext.CreateForSystem(1),
                id,
                message,
                CancellationToken.None
            );

            if (at > 0)
                Current.Ours.Add($"save {id}:{(result.IsSaved ? "taken" : "refused")}");
        }

        private static object Specific(JsonElement x) =>
            x.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.String => x.GetString()!,
                _ => x.GetInt32(),
            };

        /// <summary>A variable the lab made, by its name; Habbo's own (negative) ids as sent.</summary>
        private string VariableId(string sent)
        {
            if (!sent.StartsWith('=') && !sent.StartsWith('?'))
                return sent;

            var name = sent[1..];

            return wired
                .GetAllVariables()
                .Select(v => v.GetVarSnapshot())
                .FirstOrDefault(v => v.VariableName == name)
                ?.VariableId.ToString()
                ?? "0";
        }

        /// <summary>
        /// Ours for a WiredGetVariablesForObject: the lab's own variables, by name, each value as
        /// the packet carries it (<see cref="WiredVariableValue.ToClient"/>), as Habbo's were.
        /// </summary>
        /// <summary>
        /// Habbo's own variables the recording read, which a room gets from the host as it
        /// starts and the harness leaves out.
        /// </summary>
        private void UseHabbosOwnVariables()
        {
            if (_internal.Count == 0)
                return;

            var room = _room.Harness.Room;

            foreach (
                var type in typeof(RoomWiredSystem)
                    .Assembly.GetTypes()
                    .Where(t =>
                        !t.IsAbstract
                        && typeof(IWiredInternalVariable).IsAssignableFrom(t)
                        && t.GetConstructor([room.GetType()]) is not null
                    )
            )
            {
                var variable = (IWiredVariable)Activator.CreateInstance(type, room)!;
                var snapshot = variable.GetVarSnapshot();

                if (_internal.Contains(snapshot.VariableName))
                    room.WiredSystem.VariablesById()[snapshot.VariableId] = variable;
            }
        }

        private async Task<IEnumerable<string>> ValuesAsync(int type, int id)
        {
            var names = wired
                .GetAllVariables()
                .Select(v => v.GetVarSnapshot())
                .Where(v =>
                    _internal.Contains(v.VariableName)
                    || (!v.VariableName.StartsWith('@') && !v.VariableName.StartsWith('~'))
                )
                .ToDictionary(v => v.VariableId, v => v.VariableName);
            var values = await wired.GetAllVariablesForBindingAsync(
                new WiredVariableBinding((WiredVariableTargetType)type, Math.Abs(id)),
                Ct
            );

            return values
                .Where(v => names.ContainsKey(v.id))
                .Select(v => $"{names[v.id]}={v.value.ToClient()}");
        }
    }

    private static readonly (string Area, Regex Classes)[] AreaClasses =
    [
        ("chest", new Regex("chest|transaction|contract|currency|wallet")),
        ("variable", new Regex("^wf_(var_|.*_var(_|$)|.*var$)")),
        ("selector", new Regex("^wf_slc_")),
    ];

    private static string Area(string classname) =>
        AreaClasses.FirstOrDefault(a => a.Classes.IsMatch(classname)).Area ?? "other";

    private static string Key(JsonElement r) =>
        $"{r.GetProperty("session").GetString()}/{r.GetProperty("segment").GetInt32()}";
}

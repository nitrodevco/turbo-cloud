// Runs a scenario file against the room and writes what was sent and what Habbo answered.
var DIR = @"C:\path\to\a\working\folder\"; // holds which.txt, the scenario it names and offers.json; out-<name>.json is written here
var J = new System.Text.Json.JsonSerializerOptions { IncludeFields = true, MaxDepth = 64 };
var sc = System
    .Text.Json.JsonDocument.Parse(
        System.IO.File.ReadAllText(
            DIR
                + (
                    System.IO.File.Exists(DIR + "which.txt")
                        ? System.IO.File.ReadAllText(DIR + "which.txt").Trim()
                        : "scenario.json"
                )
        )
    )
    .RootElement;
var offers = System
    .Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(DIR + "offers.json"))
    .RootElement;
var name = sc.GetProperty("name").GetString();

// A run cut short goes on from a step ("from", counted from 1) into out-<name><part>.json.
var from = sc.TryGetProperty("from", out var fr) ? fr.GetInt32() : 1;
var part = sc.TryGetProperty("part", out var pa) ? pa.GetString() : "";
var sw = System.Diagnostics.Stopwatch.StartNew();
var rows = new List<object[]>();
var gate = new object();

void Row(params object[] r)
{
    lock (gate)
        rows.Add(
            new object[] { sw.ElapsedMilliseconds }
                .Concat(r)
                .ToArray()
        );
}

// The keys file holds what the lab placed and never the room's own furni: pickup.csx picks up all
// it names.
var keys = new Dictionary<string, Id>();
var existing = new HashSet<string>();

void KeepKeys() =>
    System.IO.File.WriteAllText(
        DIR + "keys-" + name + ".json",
        System.Text.Json.JsonSerializer.Serialize(
            keys.Where(k => !existing.Contains(k.Key))
                .ToDictionary(k => k.Key, k => k.Value.ToString())
        )
    );

if (sc.TryGetProperty("existing", out var ex))
    foreach (var p in ex.EnumerateObject())
    {
        existing.Add(p.Name);
        keys[p.Name] = FloorItems.First(f => f.Id.ToString() == p.Value.GetString()).Id;
    }
if (System.IO.File.Exists(DIR + "keys-" + name + ".json"))
    foreach (
        var p in System
            .Text.Json.JsonDocument.Parse(
                System.IO.File.ReadAllText(DIR + "keys-" + name + ".json")
            )
            .RootElement.EnumerateObject()
    )
    {
        var f = FloorItems.FirstOrDefault(x => x.Id.ToString() == p.Value.GetString());
        if (f != null)
            keys[p.Name] = f.Id;
    }

// place
if (sc.TryGetProperty("place", out var place))
    foreach (var p in place.EnumerateArray())
    {
        var key = p[0].GetString();
        var cls = p[1].GetString();
        int x = p[2].GetInt32(),
            y = p[3].GetInt32();
        if (keys.ContainsKey(key))
            continue;
        var known = new HashSet<string>(FloorItems.Select(f => f.Id.ToString()));
        var of = offers.GetProperty(cls);
        Furni got = null;
        for (int attempt = 0; attempt < 3 && got == null; attempt++)
        {
            PlaceBuildersClubFurni(
                of[0].GetInt32(),
                of[1].GetInt32(),
                x,
                y,
                p.GetArrayLength() > 4 ? p[4].GetInt32() : 0,
                "",
                attempt > 0
            );
            for (int i = 0; i < 30 && got == null; i++)
            {
                await Delay(100);
                got = FloorItems.FirstOrDefault(f =>
                    !known.Contains(f.Id.ToString()) && f.Identifier == cls && f.X == x && f.Y == y
                );
            }
        }
        if (got == null)
        {
            Log("PLACE FAILED " + key + " " + cls);
            KeepKeys();
            return;
        }
        keys[key] = got.Id;
        await Delay(350);
    }
KeepKeys();
Log("placed " + keys.Count);
await Delay(800);

// header
var head = new Dictionary<string, object>
{
    ["name"] = name,
    ["self"] = SelfAvatar.Index,
    ["keys"] = keys.ToDictionary(k => k.Key, k => k.Value.ToString()),
    ["floorPlan"] = Room.FloorPlan,
    ["entry"] = Room.EntryTile,
    ["hmWidth"] = Heightmap.Width,
    ["hm"] = Heightmap.Tiles.ToList(),
    ["users"] = Users.Select(u => new object[] { u.Index, u.X, u.Y, u.Direction, u.Name }).ToList(),
    ["bots"] = Room
        .Avatars.Where(a => a.GetType().Name == "Bot")
        .Select(u => new object[] { u.Index, u.X, u.Y, u.Direction, u.Name })
        .ToList(),
    ["items"] = FloorItems
        .Select(f =>
            new object[]
            {
                f.Id.ToString(),
                f.Kind,
                f.Identifier,
                f.X,
                f.Y,
                f.Z,
                f.Direction,
                f.Height,
                f.State,
            }
        )
        .ToList(),
    ["types"] = FloorItems
        .Select(f => f.Identifier)
        .Distinct()
        .Select(c =>
        {
            var i = GameData.Furni.GetInfo(c);
            return new object[]
            {
                c,
                i.Kind,
                i.Width,
                i.Length,
                i.CanStandOn,
                i.CanSitOn,
                i.CanLayOn,
                i.CanPutStuffOn,
            };
        })
        .ToList(),
};
sw.Restart();
var pos = FloorItems.ToDictionary(f => f.Id.ToString(), f => (f.X, f.Y, f.Z, f.Direction, f.State));
var subs = new List<IDisposable>();
subs.Add(
    OnFloorItemUpdated(f =>
    {
        var k = f.Id.ToString();
        pos.TryGetValue(k, out var o);
        var moved = o.X != f.X || o.Y != f.Y || o.Z != f.Z || o.Direction != f.Direction;
        pos[k] = (f.X, f.Y, f.Z, f.Direction, f.State);
        Row(moved ? "set" : "state", k, f.Kind, f.X, f.Y, f.Z, f.Direction, f.Height, f.State);
    })
);
subs.Add(
    OnFloorItemAdded(f =>
    {
        pos[f.Id.ToString()] = (f.X, f.Y, f.Z, f.Direction, f.State);
        Row(
            "set",
            f.Id.ToString(),
            f.Kind,
            f.X,
            f.Y,
            f.Z,
            f.Direction,
            f.Height,
            f.State,
            f.Identifier
        );
    })
);
subs.Add(OnFloorItemRemoved(f => Row("remove", f.Id.ToString())));
subs.Add(OnChat(c => Row("chat", c.Index, (int)c.Type, c.Message, c.BubbleStyle)));
subs.Add(OnAvatarEffectChanged((a, before, now) => Row("effect", a.Index, before, now)));
var watched = new List<string>
{
    "GamePlayerValue",
    "YouArePlayingGame",
    "Expression",
    "NotificationDialog",
};

// "watch" [message names]: more of what the hotel sends, kept as its bytes.
if (sc.TryGetProperty("watch", out var watch))
    watched.AddRange(watch.EnumerateArray().Select(w => w.GetString()));
foreach (var told in watched)
    subs.Add(
        OnIn(told, i =>
            Row("packet", told, Convert.ToHexString(i.Packet.Buffer.Span.Slice(0, i.Packet.Length)))
        )
    );
subs.Add(OnAvatarUpdated(a => Row("at", a.Index, a.X, a.Y, a.Direction)));

// "status" true: every status the hotel sends of an avatar, the step it is on ("mv") included.
if (sc.TryGetProperty("status", out var status) && status.GetBoolean())
    subs.Add(OnIn<Qx.Model.Messages.Incoming.UserUpdate>("UserUpdate", u =>
        {
            foreach (var a in u.Updates)
                Row("status", a.Index, a.Location.X, a.Location.Y, a.CompileStatus());
        }));

var ducks = new List<Id>();
var offered = new HashSet<string>();

int Duck(Id id) => ducks.FindIndex(d => d.ToString() == id.ToString());

// What a chest says of itself, and what the hotel tells its user of a deposit, a give or a trade.
var chestSays = new Dictionary<string, string>();

Dictionary<string, string> Says(FloorItem f)
{
    var d = System.Text.Json.JsonSerializer.SerializeToElement((object)f.Data, f.Data.GetType());
    return d.TryGetProperty("Entries", out var e)
        ? e.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ToString())
        : new();
}

foreach (var f in FloorItems.Where(f => f.Identifier.StartsWith("wf_storage")))
foreach (var e in Says(f))
    chestSays[f.Id + "/" + e.Key] = e.Value;
subs.Add(
    OnFloorItemUpdated(f =>
    {
        if (!f.Identifier.StartsWith("wf_storage"))
            return;
        var now = Says(f)
            .Where(e => !chestSays.TryGetValue(f.Id + "/" + e.Key, out var was) || was != e.Value)
            .ToDictionary(e => e.Key, e => e.Value);
        foreach (var e in now)
            chestSays[f.Id + "/" + e.Key] = e.Value;
        Row("chest", f.Id.ToString(), now);
    })
);
subs.Add(
    OnChestItemsUpdated(u =>
        Row("chestitems", u.ChestId.ToString(), u.RemovedIds.Count, u.AddedStorage.Count)
    )
);
subs.Add(OnChestCoins(c => Row("chestcoins", c.ChestId.ToString(), c.Coins, c.IsUpdate)));
subs.Add(
    OnEarningsChanged(e => Row("earnings", System.Text.Json.JsonSerializer.Serialize((object)e)))
);

// Whether Habbo says so by itself, or answers the client.
subs.Add(
    OnIn<Qx.Model.Messages.Incoming.EarningNotification>("IncomeRewardNotification", e =>
        Row("earnings", "told", System.Text.Json.JsonSerializer.Serialize((object)e))
    )
);
subs.Add(
    OnOut<Qx.Model.Messages.Outgoing.EarningStatusRequest>("IncomeRewardStatus", e =>
        Row("earnings", "asked")
    )
);
subs.Add(
    OnTransactionSuccess(t =>
        Row("tx", "success", System.Text.Json.JsonSerializer.Serialize((object)t))
    )
);
subs.Add(
    OnWiredTransactionFailed(t =>
        Row("tx", "failed", System.Text.Json.JsonSerializer.Serialize((object)t))
    )
);
subs.Add(
    OnWiredTradeCompleted(t =>
        Row("tx", "completed", System.Text.Json.JsonSerializer.Serialize((object)t))
    )
);
subs.Add(
    OnWiredTradeCancelled(t =>
        Row("tx", "cancelled", System.Text.Json.JsonSerializer.Serialize((object)t))
    )
);
subs.Add(
    OnWiredTradeInitiate(t =>
        Row("tx", "initiate", System.Text.Json.JsonSerializer.Serialize((object)t))
    )
);
subs.Add(
    OnWiredTradeItems(t =>
        Row(
            "tx",
            "items",
            t.FirstUserNumItems
                + " "
                + t.SecondUserNumItems
                + " accept "
                + t.CanAccept
                + " met "
                + t.RequirementsMetCount
        )
    )
);
subs.Add(
    OnWiredTradeItems(t =>
    {
        if (t.SecondUserNumItems > 0)
            Row("tx", "shown", string.Join(",", t.SecondUserItems.Select(i => Duck(i.ItemId))));
    })
);
subs.Add(OnInventoryItemAdded(i => Row("inventory", "+", FurniOf(i)?.Identifier, Duck(i.ItemId))));
subs.Add(
    OnWiredTradeNotification(t =>
        Row("tx", "notification", System.Text.Json.JsonSerializer.Serialize((object)t))
    )
);
subs.Add(
    OnInventoryItemRemoved(i => Row("inventory", "-", FurniOf(i)?.Identifier, Duck(i.ItemId)))
);

// The ducks are the owner's: five of them, by id, and no other.
if (
    sc.ToString().Contains("duck")
    || sc.ToString().Contains("offerfree")
    || sc.ToString().Contains("\"put\"")
)
{
    ducks = (await EnsureInventoryLoaded())
        .Where(i => FurniOf(i)?.Identifier == "duck")
        .OrderBy(i => i.Id.ToString())
        .Take(5)
        .Select(i => i.ItemId)
        .ToList();
    // "goods" {classname: how many}: furni of other types, numbered on from the five ducks.
    if (sc.TryGetProperty("goods", out var goods))
        foreach (var g in goods.EnumerateObject())
            ducks.AddRange(
                (await EnsureInventoryLoaded())
                    .Where(i => FurniOf(i)?.Identifier == g.Name)
                    .OrderBy(i => i.Id.ToString())
                    .Take(g.Value.GetInt32())
                    .Select(i => i.ItemId)
            );
    System.IO.File.WriteAllText(
        DIR + "ducks.txt",
        string.Join(",", ducks.Select(d => d.ToString()))
    );
}
TaskCompletionSource<string> saving = null;
subs.Add(OnWiredSaveSuccess(x => saving?.TrySetResult("save")));
subs.Add(OnWiredValidationError(x => saving?.TrySetResult("refused:" + x.LocalizationKey)));
Dictionary<string, string> varNames = new();
var internalNames = new HashSet<string>();
if (sc.TryGetProperty("internal", out var internals))
    foreach (var n in internals.EnumerateArray())
        internalNames.Add(n.GetString());

async Task LoadVars()
{
    var rv = await GetRoomVariables();
    varNames = rv.All.ToDictionary(v => v.VariableId, v => v.VariableName);
}

async Task<string> VarId(string s)
{
    if (!s.StartsWith("="))
        return s;
    if (!varNames.ContainsValue(s.Substring(1)))
        await LoadVars();
    return varNames.FirstOrDefault(v => v.Value == s.Substring(1)).Key ?? "0";
}

List<Id> Ids(System.Text.Json.JsonElement e) =>
    e.EnumerateArray().Select(k => keys[k.GetString()]).ToList();

List<int> Ints(System.Text.Json.JsonElement e) =>
    e.EnumerateArray().Select(k => k.GetInt32()).ToList();

async Task Read(WiredTarget t, int objectId, Id? furni, string label)
{
    if (varNames.Count == 0)
        await LoadVars();
    Row("read", (int)t, label);
    WiredVariablesObjectSnapshot v = null;
    for (int attempt = 0; attempt < 3 && v == null; attempt++)
    {
        try
        {
            v = furni.HasValue
                ? await GetVariablesForObject(t, furni.Value, 6000)
                : await GetVariablesForObject(t, objectId, 6000);
        }
        catch (TimeoutException)
        {
            await Delay(500);
        }
    }
    if (v == null)
        throw new Exception("read timed out");
    var d = new Dictionary<string, long>();
    foreach (var val in v.Values)
        if (
            varNames.TryGetValue(val.VariableId, out var n)
            && (internalNames.Contains(n) || (!n.StartsWith("@") && !n.StartsWith("~")))
        )
            d["=" + n] = val.Value;
    Row("values", (int)t, label, d);
}

string linkNet = null;
int petIndex = -1;
Id petId = default;

int Who(System.Text.Json.JsonElement e) =>
    e.ValueKind == System.Text.Json.JsonValueKind.Number ? e.GetInt32()
    : e.GetString() == "bot" ? Room.Avatars.First(a => a.GetType().Name == "Bot").Index
    : e.GetString() == "pet" ? (petIndex >= 0 ? petIndex : Pets.First().Index)
    : SelfAvatar.Index;

// Written after every step as well as at the end, so a run the hotel stalls keeps what it saw.
void Write()
{
    head["internal"] = internalNames.ToList();
    lock (gate)
    {
        head["rows"] = rows;
        System.IO.File.WriteAllText(
            DIR + "out-" + name + part + ".json",
            System.Text.Json.JsonSerializer.Serialize(head, J)
        );
    }
}

int stepNo = 0;
foreach (var s in sc.GetProperty("steps").EnumerateArray())
{
    if (Ct.IsCancellationRequested)
        break;
    if (stepNo >= from)
        Write();
    stepNo++;
    if (stepNo < from)
        continue;
    var op = s[0].GetString();
    if (ducks.Count > 0 && Users.Any(u => u.Index != SelfAvatar.Index))
    {
        Log("STOPPED at step " + stepNo + ": someone else is in the room");
        break;
    }
    try
    {
        if (op == "save")
        {
            var kind = s[1].GetString();
            var id = keys[s[2].GetString()];
            var ints = Ints(s[3]);
            var str = s[4].GetString();
            var stuff = Ids(s[5]);
            var def = s[6];
            var fs = Ints(s[7]);
            var us = Ints(s[8]);
            var vars = new List<string>();
            foreach (var v in s[9].EnumerateArray())
                vars.Add(await VarId(v.GetString()));
            var stuff2 = Ids(s[11]);
            saving = new TaskCompletionSource<string>();
            if (kind == "UpdateTrigger")
                SaveWiredTrigger(
                    new UpdateTrigger
                    {
                        FurniId = id,
                        IntParams = ints,
                        StringParam = str,
                        StuffIds = stuff,
                        StuffIds2 = stuff2,
                        FurniSourceTypes = fs,
                        UserSourceTypes = us,
                        VariableIds = vars,
                    }
                );
            else if (kind == "UpdateAction")
                SaveWiredEffect(
                    new UpdateAction
                    {
                        FurniId = id,
                        IntParams = ints,
                        StringParam = str,
                        StuffIds = stuff,
                        StuffIds2 = stuff2,
                        FurniSourceTypes = fs,
                        UserSourceTypes = us,
                        VariableIds = vars,
                        Delay = def.GetArrayLength() > 0 ? def[0].GetInt32() : 0,
                    }
                );
            else if (kind == "UpdateCondition")
                SaveWiredCondition(
                    new UpdateCondition
                    {
                        FurniId = id,
                        IntParams = ints,
                        StringParam = str,
                        StuffIds = stuff,
                        StuffIds2 = stuff2,
                        FurniSourceTypes = fs,
                        UserSourceTypes = us,
                        VariableIds = vars,
                        Quantifier = def.GetArrayLength() > 0 ? def[0].GetInt32() : 0,
                    }
                );
            else if (kind == "UpdateSelector")
                SaveWiredSelector(
                    new UpdateSelector
                    {
                        FurniId = id,
                        IntParams = ints,
                        StringParam = str,
                        StuffIds = stuff,
                        StuffIds2 = stuff2,
                        FurniSourceTypes = fs,
                        UserSourceTypes = us,
                        VariableIds = vars,
                        IsFilter = def.GetArrayLength() > 0 && def[0].GetBoolean(),
                        IsInvert = def.GetArrayLength() > 1 && def[1].GetBoolean(),
                    }
                );
            else if (kind == "UpdateAddon")
                SaveWiredAddon(
                    new UpdateAddon
                    {
                        FurniId = id,
                        IntParams = ints,
                        StringParam = str,
                        StuffIds = stuff,
                        StuffIds2 = stuff2,
                        FurniSourceTypes = fs,
                        UserSourceTypes = us,
                        VariableIds = vars,
                    }
                );
            else
                SaveWiredVariable(
                    new UpdateVariable
                    {
                        FurniId = id,
                        IntParams = ints,
                        StringParam = str,
                        StuffIds = stuff,
                        StuffIds2 = stuff2,
                        FurniSourceTypes = fs,
                        UserSourceTypes = us,
                        VariableIds = vars,
                    }
                );
            var done = await Task.WhenAny(saving.Task, Task.Delay(5000));
            var res = done == saving.Task ? saving.Task.Result : "timeout";
            Row(
                res,
                kind,
                id.ToString(),
                ints,
                str,
                stuff.Select(i => i.ToString()).ToList(),
                def,
                fs,
                us,
                s[9],
                s[10],
                stuff2.Select(i => i.ToString()).ToList()
            );
            if (kind == "UpdateVariable")
            {
                await Delay(600);
                try
                {
                    await LoadVars();
                }
                catch (Exception)
                {
                    await Delay(1000);
                    await LoadVars();
                }
            }
            if (res != "save")
                Log("step " + stepNo + " " + s[2].GetString() + " -> " + res);
            await Delay(250);
        }
        else if (op == "click")
        {
            Row("click", keys[s[1].GetString()].ToString());
            ClickFloorItem(keys[s[1].GetString()]);
            await Delay(s.GetArrayLength() > 2 ? s[2].GetInt32() : 1500);
        }
        else if (op == "use")
        {
            Row("use", keys[s[1].GetString()].ToString(), s[2].GetInt32());
            UseFurni(
                FloorItems.First(f => f.Id.ToString() == keys[s[1].GetString()].ToString()),
                s[2].GetInt32()
            );
            await Delay(s.GetArrayLength() > 3 ? s[3].GetInt32() : 1500);
        }
        else if (op == "say")
        {
            Row("say", s[1].GetString());
            Talk(s[1].GetString());
            await Delay(s.GetArrayLength() > 2 ? s[2].GetInt32() : 1500);
        }
        else if (op == "wait")
            await Delay(s[1].GetInt32());
        else if (op == "readf")
            await Read(
                WiredTarget.Furni,
                0,
                keys[s[1].GetString()],
                keys[s[1].GetString()].ToString()
            );
        else if (op == "readu")
            await Read(
                WiredTarget.User,
                s.GetArrayLength() > 1 ? Who(s[1]) : SelfAvatar.Index,
                null,
                (s.GetArrayLength() > 1 ? Who(s[1]) : SelfAvatar.Index).ToString()
            );
        else if (op == "readg")
            await Read(WiredTarget.Global, 0, null, "0");
        else if (op == "clickuser")
        {
            var who = Who(s[1]);
            Row("clickuser", who);
            try
            {
                await ClickWiredUser(who, 4000);
            }
            catch (Exception) { }
            await Delay(s.GetArrayLength() > 2 ? s[2].GetInt32() : 1500);
        }
        else if (op == "placepet")
        {
            var pet = (await EnsurePetInventoryLoaded(8000)).First(p => p.Name == s[1].GetString());
            SendToServer("PlacePet", (int)pet.Id, s[2].GetInt32(), s[3].GetInt32());
            Pet got = null;
            for (int i = 0; i < 40 && got == null; i++)
            {
                await Delay(100);
                got = Pets.FirstOrDefault(p => p.Name == s[1].GetString());
            }
            petIndex = got.Index;
            petId = pet.Id;
            Row("pet", got.Index, got.X, got.Y, got.Direction, got.Name);
            await Delay(300);
        }
        else if (op == "removepet")
        {
            Row("leave", petIndex);
            RemovePet(petId);
            await Delay(800);
        }
        else if (op == "link")
        {
            var lid = keys[s[1].GetString()];
            var made = await CreateWiredLinkNetwork(lid, s[2].GetString(), true, 8000);
            await Delay(500);
            var cfg = await GetWiredLinkConfiguration(lid, true, 8000);
            var net = cfg.Networks.First(n => n.ToString().Contains(s[2].GetString()));
            linkNet = (string)
                net.GetType()
                    .GetProperties()
                    .First(p => p.PropertyType == typeof(string) && p.Name.Contains("Id"))
                    .GetValue(net);
            var saved = await SaveWiredLinkConfiguration(lid, linkNet, true, true, 8000);
            Row("link", lid.ToString(), s[2].GetString(), made.ToString(), saved.ToString());
            await Delay(500);
        }
        else if (op == "linkto")
        {
            // A Link joins a network another room's Link made.
            var lid = keys[s[1].GetString()];
            var cfg = await GetWiredLinkConfiguration(lid, true, 8000);
            var net = cfg.Networks.First(n => n.ToString().Contains(s[2].GetString()));
            linkNet = (string)
                net.GetType()
                    .GetProperties()
                    .First(p => p.PropertyType == typeof(string) && p.Name.Contains("Id"))
                    .GetValue(net);
            var saved = await SaveWiredLinkConfiguration(
                lid,
                linkNet,
                s[3].GetBoolean(),
                true,
                8000
            );
            Row("linkto", lid.ToString(), s[2].GetString(), saved.ToString());
            await Delay(500);
        }
        else if (op == "linklocal")
        {
            var saved = await SaveWiredLinkConfiguration(
                keys[s[1].GetString()],
                linkNet,
                s[2].GetBoolean(),
                true,
                8000
            );
            Row("linklocal", s[2].GetBoolean(), saved.ToString());
            await Delay(800);
        }
        else if (op == "unlink")
        {
            var gone = await DeleteWiredLinkNetwork(keys[s[1].GetString()], linkNet, true, 8000);
            Row("unlink", gone.ToString());
            await Delay(500);
        }
        else if (op == "walk")
        {
            Row("walk", s[1].GetInt32(), s[2].GetInt32());
            Walk(s[1].GetInt32(), s[2].GetInt32());
            await Delay(s.GetArrayLength() > 3 ? s[3].GetInt32() : 4000);
        }
        // ["walkto", x, y]: walks there and waits until it stands there
        else if (op == "walkto")
        {
            Row("walk", s[1].GetInt32(), s[2].GetInt32());
            Walk(s[1].GetInt32(), s[2].GetInt32());
            for (
                int i = 0;
                i < 160 && (SelfAvatar.X != s[1].GetInt32() || SelfAvatar.Y != s[2].GetInt32());
                i++
            )
                await Delay(100);
            await Delay(700);
            if (SelfAvatar.X != s[1].GetInt32() || SelfAvatar.Y != s[2].GetInt32())
                throw new Exception("stands on " + SelfAvatar.X + "," + SelfAvatar.Y);
        }
        // ["clickon", key, x, y, ms]: clicks once the walker is told to step onto (x, y)
        else if (op == "clickon")
        {
            var onto = "/mv " + s[2].GetInt32() + "," + s[3].GetInt32() + ",";
            var stepping = new TaskCompletionSource<bool>();
            using (OnIn<Qx.Model.Messages.Incoming.UserUpdate>("UserUpdate", u =>
                {
                    if (
                        u.Updates.Any(a =>
                            a.Index == SelfAvatar.Index && a.CompileStatus().Contains(onto)
                        )
                    )
                        stepping.TrySetResult(true);
                }))
                if (await Task.WhenAny(stepping.Task, Task.Delay(15000)) != stepping.Task)
                    throw new Exception("never stepped" + onto);
            await Delay(150);
            Row("click", keys[s[1].GetString()].ToString());
            ClickFloorItem(keys[s[1].GetString()]);
            await Delay(s[4].GetInt32());
        }
        // "Skip" of a camera wired controls: the room's owner always may.
        else if (op == "skip")
        {
            Row("skip");
            SkipCinematic();
            await Delay(1000);
        }
        else if (op == "expression" || op == "dance" || op == "sign")
        {
            Row(op, s[1].GetInt32());
            if (op == "expression")
                Expression(s[1].GetInt32());
            else if (op == "dance")
                Dance(s[1].GetInt32());
            else
                Sign(s[1].GetInt32());
            await Delay(1500);
        }
        else if (op == "note")
            Row("note", s[1].GetString());
        else if (op == "config")
        {
            // What the box holds now, as its editor would open it.
            var c = await GetWiredConfig(keys[s[1].GetString()], 8000);
            Row(
                "config",
                keys[s[1].GetString()].ToString(),
                c.IntParams,
                c.StringParam,
                c.StuffIds.Select(i => i.ToString()).ToList(),
                c.StuffIds2.Select(i => i.ToString()).ToList(),
                c.VariableIds,
                c.FurniSourceTypes,
                c.UserSourceTypes,
                c.DelayInPulses,
                c.QuantifierCode,
                c.IsFilter,
                c.IsInvert
            );
            await Delay(300);
        }
        else if (op == "placeduck")
        {
            var duck = (await EnsureInventoryLoaded()).First(i =>
                i.ItemId.ToString() == ducks[4].ToString()
            );
            PlaceFloorItem(duck, new Point(s[2].GetInt32(), s[3].GetInt32()), 0);
            for (int i = 0; i < 40 && !keys.ContainsKey(s[1].GetString()); i++)
            {
                await Delay(100);
                var there = FloorItems.FirstOrDefault(f => f.Identifier == "duck");
                if (there != null)
                    keys[s[1].GetString()] = there.Id;
            }
            await Delay(400);
        }
        else if (op == "pickduck")
        {
            PickupFurni(
                FloorItems.First(f => f.Id.ToString() == keys[s[1].GetString()].ToString()),
                true
            );
            await Delay(1200);
        }
        // ["contract", key, 0 payment / 1 trade / 2 reward, ducks given, ducks got, payment mode]
        // or, for ducks given, the options: [[[type id, amount], ...the option's elements], ...] and,
        // for ducks got, one option's elements. "c" for a type id is credits. A seventh value goes on
        // after a refusal, an eighth is the earnings category.
        else if (op == "contract")
        {
            TradeRequirementRule Option(System.Text.Json.JsonElement elements) =>
                new(
                    elements
                        .EnumerateArray()
                        .Select(e =>
                            e[0].ValueKind == System.Text.Json.JsonValueKind.String
                                ? new TradeRequirementNode(0, e[1].GetInt32(), null)
                                : new TradeRequirementNode(
                                    1,
                                    e[1].GetInt32(),
                                    new ChestItemType(false, e[0].GetInt32(), "")
                                )
                        )
                        .ToArray()
                );
            TradeRequirementRule Ducks(int n) =>
                new(
                    n > 0
                        ? new[]
                        {
                            new TradeRequirementNode(1, n, new ChestItemType(false, 179, "")),
                        }
                        : new TradeRequirementNode[0]
                );
            var options = s[3].ValueKind == System.Text.Json.JsonValueKind.Array;
            var gives = options ? 0 : s[3].GetInt32();
            var gets = s[4].ValueKind == System.Text.Json.JsonValueKind.Array;
            var saidOfIt = await UpdateContract(
                new WiredContractContents(
                    (int)keys[s[1].GetString()],
                    (short)s[2].GetInt32(),
                    // The client leaves out the side a payment or a reward has not.
                    new TradeRequirementRulesDefinition(
                        options ? s[3].EnumerateArray().Select(Option).ToArray()
                            : gives > 0 ? new[] { Ducks(gives) }
                            : s[2].GetInt32() == 0 ? new TradeRequirementRule[0]
                            : null,
                        gets ? Option(s[4])
                            : s[4].GetInt32() > 0 ? Ducks(s[4].GetInt32())
                            : null
                    ),
                    (short)s[5].GetInt32(),
                    "",
                    "generic",
                    s.GetArrayLength() > 7 ? s[7].GetInt16() : (short)11,
                    false,
                    ""
                )
            );
            Row(
                "contract",
                keys[s[1].GetString()].ToString(),
                saidOfIt.IsSuccess,
                saidOfIt.FailCode
            );
            if (!saidOfIt.IsSuccess && !(s.GetArrayLength() > 6 && s[6].GetBoolean()))
                throw new Exception(
                    "contract " + s[1].GetString() + " refused " + saidOfIt.FailCode
                );
            await Delay(300);
        }
        // ["put", key, duck, duck...]: a deposit of these ducks
        else if (op == "put")
        {
            Row("put", string.Join(",", s.EnumerateArray().Skip(2).Select(d => d.GetInt32())));
            StartAddingToChest(keys[s[1].GetString()]);
            await Delay(500);
            WiredTradeAddItems(
                s.EnumerateArray().Skip(2).Select(d => ducks[d.GetInt32()]).ToList()
            );
            await Delay(500);
            WiredTradeConfirm(false);
            await Delay(3300);
            WiredTradeConfirm(true);
            await Delay(1000);
        }
        else if (op == "offer" || op == "unoffer")
        {
            Row(op, string.Join(",", s.EnumerateArray().Skip(1).Select(d => d.GetInt32())));
            var these = s.EnumerateArray().Skip(1).Select(d => ducks[d.GetInt32()]).ToList();
            if (op == "offer")
                WiredTradeAddItems(these);
            else
                WiredTradeRemoveItems(these);
            await Delay(500);
        }
        // ["offerfree", n]: n of the five that are in the inventory and not offered yet
        else if (op == "offerfree")
        {
            var held = (await EnsureInventoryLoaded()).Select(i => i.ItemId.ToString()).ToHashSet();
            var these = ducks
                .Where(d => held.Contains(d.ToString()) && !offered.Contains(d.ToString()))
                .Take(s[1].GetInt32())
                .ToList();
            foreach (var d in these)
                offered.Add(d.ToString());
            Row("offer", string.Join(",", these.Select(Duck)));
            WiredTradeAddItems(these);
            await Delay(500);
        }
        else if (op == "accept" || op == "confirm")
        {
            if (op == "confirm")
                offered.Clear();
            Row(op);
            WiredTradeConfirm(op == "confirm");
            await Delay(s[1].GetInt32());
        }
        else if (op == "startput")
        {
            Row("put", "asked");
            StartAddingToChest(keys[s[1].GetString()]);
            await Delay(1000);
        }
        else if (op == "canceltrade")
        {
            Row(op);
            offered.Clear();
            WiredTradeCancel();
            await Delay(800);
        }
        else if (op == "deposit")
        {
            Row("deposit", keys[s[1].GetString()].ToString(), s[2].GetInt32());
            // As the window does it: offer, accept, and confirm once its countdown has run.
            StartAddingToChest(keys[s[1].GetString()]);
            await Delay(1200);
            Row("offer", s[2].GetInt32());
            WiredTradeAddItems(ducks.Take(s[2].GetInt32()).ToList());
            await Delay(1000);
            Row("accept");
            WiredTradeConfirm(false);
            await Delay(4000);
            Row("confirm");
            WiredTradeConfirm(true);
            await Delay(2500);
        }
        else if (op == "withdraw")
        {
            Row("withdraw", keys[s[1].GetString()].ToString(), s[2].GetInt32());
            SendToServer(
                MessageKeys.Wired.Chests.WithdrawItems,
                new Qx.Model.Wired.WithdrawItemsFromChest(
                    keys[s[1].GetString()],
                    new ChestItemType(false, 179, ""),
                    s[2].GetInt32()
                )
            );
            await Delay(1800);
        }
        // The purse, and what waits in the earnings window.
        else if (op == "balance")
            Row(
                "balance",
                Credits,
                (await GetEarningsByCategory())
                    .Where(e => e.Credits > 0)
                    .ToDictionary(e => e.Category.ToString(), e => e.Credits)
            );
        else if (op == "withdrawcoins")
        {
            Row("withdrawcoins", keys[s[1].GetString()].ToString(), s[2].GetInt32());
            // As the window sends it: QX's own method refuses 0.
            SendToServer(
                MessageKeys.Wired.Chests.WithdrawCoins,
                new Qx.Model.Wired.WithdrawCoinsFromChest(keys[s[1].GetString()], s[2].GetInt32())
            );
            await Delay(1800);
        }
        else if (op == "withdrawall")
        {
            Row("withdrawall", keys[s[1].GetString()].ToString());
            WithdrawAllFromChest(keys[s[1].GetString()]);
            await Delay(1800);
        }
        else if (op == "lock")
        {
            Row("lock", keys[s[1].GetString()].ToString(), s[2].GetBoolean());
            // Its other options as they are.
            var says = Says(
                FloorItems.First(f => f.Id.ToString() == keys[s[1].GetString()].ToString())
            );
            SetChestOptions(
                keys[s[1].GetString()],
                s[2].GetBoolean(),
                says["auto_lock"] == "1",
                int.Parse(says["capacity"])
            );
            await Delay(1500);
        }
        // ["capacity", key, n]
        else if (op == "capacity")
        {
            Row("capacity", keys[s[1].GetString()].ToString(), s[2].GetInt32());
            var says = Says(
                FloorItems.First(f => f.Id.ToString() == keys[s[1].GetString()].ToString())
            );
            SetChestOptions(
                keys[s[1].GetString()],
                says["locked"] == "1",
                says["auto_lock"] == "1",
                s[2].GetInt32()
            );
            await Delay(1500);
        }
        else if (op == "open")
        {
            Row("open", keys[s[1].GetString()].ToString());
            OpenChest(keys[s[1].GetString()]);
            await Delay(s[2].GetInt32());
        }
        else if (op == "close")
        {
            Row("close", keys[s[1].GetString()].ToString());
            CloseChest(keys[s[1].GetString()]);
            await Delay(s[2].GetInt32());
        }
        // ["box", key]: what the box's editor opens with
        else if (op == "box")
        {
            var c = await GetWiredConfig(keys[s[1].GetString()], 8000);
            Row(
                "box",
                keys[s[1].GetString()].ToString(),
                c.IntParams,
                c.StringParam,
                c.VariableIds.Select(v => varNames.GetValueOrDefault(v, v)),
                c.FurniSourceTypes,
                c.UserSourceTypes
            );
            await Delay(500);
        }
        // ["label", key, characters] or ["label", key, colour, visibility, always open]
        else if (op == "label")
        {
            var label = (int)keys[s[1].GetString()];
            if (s.GetArrayLength() == 3)
                SendToServer(
                    "SetFurnitureLabelData",
                    new SetFurnitureLabelData(label, new string('a', s[2].GetInt32()))
                );
            else
                SendToServer(
                    "SetFurnitureLabelSettings",
                    new SetFurnitureLabelSettings(
                        label,
                        s[2].GetInt32(),
                        (WiredLabelVisibility)s[3].GetInt32(),
                        s[4].GetBoolean()
                    )
                );
            await Delay(1200);
            var shown = GetWiredOverlays().Labels.First(l => (int)l.FurnitureId == label);
            Row(
                "label",
                s[2].GetInt32(),
                shown.Text.Length,
                shown.Color,
                (int)shown.Visibility,
                shown.AlwaysOpen
            );
        }
        // ["logs", n]: the newest lines of the room's wired log
        else if (op == "logs")
            Row(
                "logs",
                System.Text.Json.JsonSerializer.Serialize(
                    (object)await GetWiredRoomLogs(1, s[1].GetInt32())
                )
            );
        else if (op == "pickup")
        {
            // Confirmed: a variable furni asks first, and the popup would wait for the user.
            PickupFurni(FloorItems.First(f => f.Id == keys[s[1].GetString()]), true);
            await Delay(600);
        }
        else if (op == "move")
        {
            // Moved as it faces: a furni of two tiles turned to 0 would cover others.
            var mid = keys[s[1].GetString()];
            var facing = (int)FloorItems.First(f => f.Id.ToString() == mid.ToString()).Direction;
            Row("move", mid.ToString(), s[2].GetInt32(), s[3].GetInt32());
            MoveFloorItem(mid, s[2].GetInt32(), s[3].GetInt32(), facing);
            await Delay(s.GetArrayLength() > 4 ? s[4].GetInt32() : 1200);
        }
    }
    catch (Exception e)
    {
        Row("error", stepNo, op, e.Message);
        Log("step " + stepNo + " " + op + " error " + e.Message);
    }
}
await Delay(2500);
foreach (var d in subs)
    d.Dispose();
Write();
Log("done " + name + " rows " + rows.Count + " ms " + sw.ElapsedMilliseconds);

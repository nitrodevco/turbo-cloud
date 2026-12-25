// Runs a scenario file against the room and writes what was sent and what Habbo answered.
var DIR = @"C:\path\to\a\working\folder\"; // holds which.txt, the scenario it names and offers.json; out-<name>.json is written here
var J = new System.Text.Json.JsonSerializerOptions { IncludeFields = true, MaxDepth = 64 };
var sc = System
    .Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(DIR + (System.IO.File.Exists(DIR + "which.txt") ? System.IO.File.ReadAllText(DIR + "which.txt").Trim() : "scenario.json")))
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

var keys = new Dictionary<string, Id>();
if (sc.TryGetProperty("existing", out var ex))
    foreach (var p in ex.EnumerateObject())
        keys[p.Name] = FloorItems.First(f => f.Id.ToString() == p.Value.GetString()).Id;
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
            System.IO.File.WriteAllText(
                DIR + "keys-" + name + ".json",
                System.Text.Json.JsonSerializer.Serialize(
                    keys.ToDictionary(k => k.Key, k => k.Value.ToString())
                )
            );
            return;
        }
        keys[key] = got.Id;
        await Delay(350);
    }
System.IO.File.WriteAllText(
    DIR + "keys-" + name + ".json",
    System.Text.Json.JsonSerializer.Serialize(
        keys.ToDictionary(k => k.Key, k => k.Value.ToString())
    )
);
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
foreach (var told in new[] { "GamePlayerValue", "YouArePlayingGame", "Expression" })
    subs.Add(OnIn(told, i => Row("packet", told, Convert.ToHexString(i.Packet.Buffer.Span.Slice(0, i.Packet.Length)))));
subs.Add(OnAvatarUpdated(a => Row("at", a.Index, a.X, a.Y, a.Direction)));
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
            var saved = await SaveWiredLinkConfiguration(lid, linkNet, s[3].GetBoolean(), true, 8000);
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

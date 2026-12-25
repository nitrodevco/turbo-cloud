// Picks up what the last scenario written placed, and says what is left. Builders Club furni are
// numbered per room, so another scenario's keys file can name the owner's own furni: run it in the
// room the scenario was recorded in.
var DIR = @"C:\path\to\a\working\folder\"; // the recorder's
var file = System.IO.File.Exists(DIR + "which.txt")
    ? System.IO.File.ReadAllText(DIR + "which.txt").Trim()
    : "scenario.json";
var name = System
    .Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(DIR + file))
    .RootElement.GetProperty("name")
    .GetString();
var mine = System
    .Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(DIR + "keys-" + name + ".json"))
    .RootElement.EnumerateObject()
    .Select(p => p.Value.GetString())
    .ToHashSet();
for (int round = 0; round < 4; round++)
{
    var left = FloorItems.Where(f => mine.Contains(f.Id.ToString())).ToList();
    if (left.Count == 0)
        break;
    foreach (var f in left)
    {
        // Confirmed: a variable furni asks first, and the popup would wait for the user.
        PickupFurni(f, true);
        await Delay(130);
    }
    await Delay(1200);
}
Log("mine left " + FloorItems.Count(f => mine.Contains(f.Id.ToString())) + ", furni in the room " + FloorItems.Count());

using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace Turbo.Habbo.Client;

/// <summary>A chat style: its flags, its reg points as compact JSON, and its bitmaps by file.</summary>
public sealed record ChatStyle(
    int Id,
    string AssetId,
    JsonObject Flags,
    string RegPoints,
    Dictionary<string, byte[]> Bitmaps
)
{
    public bool Flag(string name) =>
        Flags[name] is JsonValue value && value.TryGetValue<bool>(out var on) && on;
}

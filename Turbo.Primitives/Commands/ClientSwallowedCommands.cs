using System;
using System.Collections.Frozen;

namespace Turbo.Primitives.Commands;

/// <summary>
/// The <c>:words</c> the client runs itself whoever types them (<c>ChatInputWidgetHandler</c>), so
/// the server never sees them. The set grows with the client's version, so registering one of these
/// names is allowed but warned: it will not work for players on that client. <c>kick</c> and
/// <c>mute</c> are absent on purpose: the client sends them to the server from security level 4. So
/// are those it runs for some and says for others (<c>kiss</c>, <c>jump</c>, <c>news</c>...).
/// </summary>
public static class ClientSwallowedCommands
{
    public static FrozenSet<string> Names { get; } =
        new[]
        {
            "shake",
            "sign",
            "chooser",
            "furni",
            "zoom",
            "visit",
            "roomid",
            "ignore",
            "floor",
            "fps",
            "screenshot",
            "wired",
            "lang",
            "unignore",
            "bcfloor",
            "reload",
            "rollback",
            "idle",
            "drop",
            "dropitem",
            "ping",
            "showstats",
            "hidemouse",
            "fs",
            "fullscreen",
            "flip",
            "iddqd",
            "demonictriggers",
            "cam",
            "camera",
            "donate",
            "uc",
            "anew",
            "avisit",
            "aalert",
            "wf",
            "var",
            "variables",
            "inspect",
            "inspection",
            "playtest",
            "wiredreset",
        }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
}

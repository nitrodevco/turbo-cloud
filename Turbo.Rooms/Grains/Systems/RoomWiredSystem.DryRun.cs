using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Grains.Systems;

/// <summary>
/// Asking a stack what it would do, without running it: a Says Keyword box hides a line only
/// when its stack would take the line, and the chat path has to know before the line is shown.
/// </summary>
public sealed partial class RoomWiredSystem
{
    // The Says Keyword triggers of the built stacks, listed when the stacks are rebuilt.
    private List<WiredTriggerHabboSaysKeyword> _chatTriggers = [];

    /// <summary>
    /// The Says Keyword boxes a chat line can reach: those of the built stacks or, while stacks
    /// wait to be rebuilt (a box placed or saved a moment ago is in none yet), every one in the
    /// room. The chat path walked the room's furni for them on every line, in a room without
    /// one too.
    /// </summary>
    public IEnumerable<WiredTriggerHabboSaysKeyword> ChatTriggers =>
        _dirtyStackIds.Count > 0
            ? FurniModule.LogicsOf<WiredTriggerHabboSaysKeyword>()
            : _chatTriggers;

    private void ListChatTriggers() =>
        _chatTriggers = [
            .. _stacksById
                .Values.SelectMany(x => x.Triggers)
                .OfType<WiredTriggerHabboSaysKeyword>(),
        ];

    /// <summary>
    /// Whether <paramref name="trigger"/> would fire its stack's effects for
    /// <paramref name="evt"/> now: wired is on, the trigger takes the event and the stack's
    /// conditions pass. The selectors and add-ons are applied to a throwaway context and nothing
    /// runs or flashes; an add-on that keeps a count (Execution Limit) is asked without counting.
    /// A stack not built yet (the box was just placed or saved) cannot be asked: the trigger
    /// alone then decides, as the stack will be asked once it is built.
    /// </summary>
    public async Task<bool> WouldPassAsync(
        IWiredTrigger trigger,
        RoomEvent evt,
        CancellationToken ct
    ) => (await AskAsync(trigger, evt, ct)).Passes;

    /// <summary>
    /// Who may see a line, when the stack of a Says Keyword it fires holds "Set Speech
    /// Visibility"; null when nothing narrows it. Asked like <see cref="WouldPassAsync"/>, before
    /// the line goes out. Several of them: whoever one of them lets see it, with the colour of one
    /// drawn for each line, be it one that lets nobody see it (official client capture 2026-12-23).
    /// </summary>
    internal async Task<WiredSpeechVisibility?> GetSpeechVisibilityAsync(
        RoomEvent evt,
        CancellationToken ct
    )
    {
        var audience = new HashSet<PlayerId>();
        var colors = new List<int>();

        foreach (
            var stack in _stacksById
                .Values.Where(x => x.Actions.Any(y => y is WiredActionSetSpeechVisibility))
                .ToList()
        )
        foreach (var trigger in stack.Triggers.OfType<WiredTriggerHabboSaysKeyword>().ToList())
        {
            if (await AskAsync(trigger, evt, ct) is not (true, { } ctx))
                continue;

            foreach (var action in stack.Actions.OfType<WiredActionSetSpeechVisibility>().ToList())
            {
                colors.Add(action.Color);
                audience.UnionWith(action.GetAudience(ctx).Select(x => x.PlayerId));
            }
        }

        return colors.Count == 0
            ? null
            : new WiredSpeechVisibility(audience, colors[Random.Shared.Next(colors.Count)]);
    }

    /// <summary>The answer, and the throwaway context it was found with when there is a stack.</summary>
    private async Task<(bool Passes, WiredProcessingContext? Context)> AskAsync(
        IWiredTrigger trigger,
        RoomEvent evt,
        CancellationToken ct
    )
    {
        if (_disabledBy.Count > 0 || IsKilled(NowMs()))
            return (false, null);

        foreach (var stack in _stacksById.Values)
        {
            if (stack is null || !stack.Triggers.Contains(trigger))
                continue;

            if (!await trigger.MatchesEventAsync(evt, ct))
                return (false, null);

            var ctx = await CreateFiringContextAsync(trigger, evt, stack, dryRun: true, ct);
            var outer = _contextValues;
            var outerRunning = _running;

            _contextValues = ctx.ContextValues;
            _running = new WiredRunningExecution(
                ctx.SelectorPool,
                ctx.Signal,
                ctx.Event,
                ctx.Trigger
            );

            try
            {
                return (await DecideAsync(ctx, calledByStack: false, ct) == true, ctx);
            }
            finally
            {
                _contextValues = outer;
                _running = outerRunning;
            }
        }

        return (await trigger.MatchesEventAsync(evt, ct), null);
    }
}

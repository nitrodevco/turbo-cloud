using System;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Players;
using Turbo.Runtime;

namespace Turbo.Achievements;

/// <summary>
/// Copy-on-write, so a fact being told keeps the listeners it read while a plugin loads or unloads. A listener runs in the unit of work of whoever recorded the
/// fact (a room, a wallet, an inventory), so its exception stops here instead of failing theirs.
/// </summary>
public sealed class AchievementFactListenerRegistry(ILogger<AchievementFactListenerRegistry> logger)
    : IAchievementFactListenerRegistry
{
    private readonly CopyOnWriteList<IAchievementFactListener> _listeners = new();

    public IDisposable Register(IEnumerable<IAchievementFactListener> listeners) =>
        _listeners.Add(listeners);

    public void NotifyFactRecorded(PlayerId playerId, AchievementFact fact)
    {
        foreach (var listener in _listeners.Items)
        {
            try
            {
                listener.OnFactRecorded(playerId, fact);
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "Achievement fact listener {Listener} failed on {Source} of player {PlayerId}",
                    listener.GetType().Name,
                    fact.Source,
                    playerId
                );
            }
        }
    }
}

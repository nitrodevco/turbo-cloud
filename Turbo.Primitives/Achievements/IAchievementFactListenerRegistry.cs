using System;
using System.Collections.Generic;
using Turbo.Primitives.Players;

namespace Turbo.Primitives.Achievements;

/// <summary>
/// The <see cref="IAchievementFactListener"/>s in use now, core's and the live plugins'. The
/// recorder asks it as each fact is recorded, so a listener registered while the hotel runs hears
/// the very next one, and one whose registration is disposed hears no more.
/// </summary>
public interface IAchievementFactListenerRegistry
{
    /// <summary>Registers <paramref name="listeners"/>; disposing the result removes them.</summary>
    IDisposable Register(IEnumerable<IAchievementFactListener> listeners);

    /// <summary>Tells every listener, in registration order; one that throws is logged and skipped.</summary>
    void NotifyFactRecorded(PlayerId playerId, AchievementFact fact);
}

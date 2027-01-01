using Turbo.Primitives.Players;

namespace Turbo.Primitives.Achievements;

/// <summary>
/// Hears every valid fact as it is recorded, whether or not an achievement counts it, for the
/// progressions that count the same player actions (quests, reward tracks). A public class
/// implementing it is found as its assembly is scanned, core's or a plugin's, built once with that
/// assembly's services, and hears facts until the plugin unloads.
/// <para>
/// It runs inside the caller's unit of work, before that is saved, so it must not block: hand the
/// fact on and return. One that throws is logged and skipped; the fact is recorded and the other
/// listeners hear it all the same.
/// </para>
/// </summary>
public interface IAchievementFactListener
{
    void OnFactRecorded(PlayerId playerId, AchievementFact fact);
}

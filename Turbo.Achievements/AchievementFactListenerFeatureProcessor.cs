using System;
using System.Collections.Generic;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Plugins;
using Turbo.Runtime.AssemblyProcessing;

namespace Turbo.Achievements;

/// <summary>
/// Registers the <see cref="IAchievementFactListener"/>s an assembly declares: this one's own
/// (quests, reward tracks) as the hotel starts, a plugin's while it is loaded.
/// </summary>
internal sealed class AchievementFactListenerFeatureProcessor(
    IAchievementFactListenerRegistry registry
) : AssigneeFeatureProcessor<IAchievementFactListener>
{
    protected override IDisposable Register(
        IReadOnlyList<IAchievementFactListener> found,
        IServiceProvider services
    )
    {
        foreach (var listener in found)
            services.Contributes(PluginContributionKinds.LISTENER, listener.GetType().Name);

        return registry.Register(found);
    }
}

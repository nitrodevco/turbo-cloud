using System;

namespace Turbo.Primitives.Settings;

/// <summary>
/// Refuses a change the panel makes to a config section for what it changes from: a validator sees
/// only the values a change would leave, so it can't tell that an address moved away from the
/// secret saved for it. A module registers one as a singleton; the settings ask it before a value
/// is saved.
/// </summary>
public interface ISettingsChangeGuard
{
    /// <summary>The config class it watches.</summary>
    public Type ConfigType { get; }

    /// <summary>
    /// Why the section may not go from <paramref name="before"/> to <paramref name="after"/>, both
    /// of <see cref="ConfigType"/>; null when it may.
    /// </summary>
    public string? Refuse(object before, object after);
}

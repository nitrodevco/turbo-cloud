using System;
using Turbo.Rooms.Configuration;

namespace Turbo.Rooms.Wired;

/// <summary>
/// What one user may still press in wired windows and context menus:
/// <see cref="WiredConfig.UiInputBurst"/> at once, and one more every
/// <see cref="WiredConfig.UiInputRefillMs"/>.
/// </summary>
internal sealed class WiredPressBucket(WiredConfig config)
{
    private double _left = config.UiInputBurst;
    private long _countedAtMs = long.MinValue;

    /// <summary>Takes one press; false when none is left.</summary>
    public bool TryTake(long now)
    {
        if (_countedAtMs != long.MinValue)
            _left = Math.Min(
                config.UiInputBurst,
                _left + (double)(now - _countedAtMs) / config.UiInputRefillMs
            );

        _countedAtMs = now;

        if (_left < 1)
            return false;

        _left--;

        return true;
    }
}

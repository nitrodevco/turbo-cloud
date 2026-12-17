using System.Collections.Generic;
using Turbo.Primitives.Players;

namespace Turbo.Rooms.Wired;

/// <summary>Who a "Set Speech Visibility" lets see a line, and the colour of the mark on it.</summary>
internal sealed record WiredSpeechVisibility(IReadOnlySet<PlayerId> Audience, int Color);

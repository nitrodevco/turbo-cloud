using System.Collections.Generic;

namespace Turbo.Habbo.Client;

/// <summary>The styles of a chat library, and its other bitmaps named as the bundle holds them.</summary>
public sealed record ChatStyles(List<ChatStyle> Styles, List<(string Name, byte[] Data)> Library);

namespace Turbo.Main.Startup;

/// <summary>When <c>Turbo.Main setup</c> hands out a link that makes whoever opens it the owner.</summary>
internal enum SetupOwnerLink
{
    /// <summary>While nobody owns the hotel.</summary>
    WhenNobodyIs,

    /// <summary>Also when somebody does: for another owner, or one who lost their passkey.</summary>
    Always,

    Never,
}

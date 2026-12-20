using Turbo.Primitives.Players.Wallet;

namespace Turbo.Achievements.Content;

/// <summary>
/// A level's reward in a pack. The wallet's (the handler when none is named, at version 1) pays
/// <see cref="Amount"/> of a currency named by what it is (<see cref="CurrencyKeys"/>:
/// <c>activity_points:0</c> is duckets), never by a hotel's name or row for it. Another handler
/// reads its own <see cref="Payload"/> (<c>{}</c> when left out).
/// </summary>
internal sealed record AchievementContentReward(
    string? Handler,
    int? Version,
    string? Currency,
    int? Amount,
    string? Payload
);

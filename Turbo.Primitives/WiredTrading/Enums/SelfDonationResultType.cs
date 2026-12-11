namespace Turbo.Primitives.WiredTrading.Enums;

/// <summary>
/// <c>SelfDonationResult</c>'s code, by the text the client's <c>SelfDonationTool</c> shows for
/// each: <c>selfdonation.result.success</c>, <c>.not_allowed</c>, and <c>.failed</c> for 2 and
/// anything else.
/// </summary>
public enum SelfDonationResultType
{
    Success = 0,
    NotAllowed = 1,
    Failed = 2,
}

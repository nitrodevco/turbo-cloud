namespace Turbo.Admin.Content;

/// <summary>One item of a batch an editor saves: the row to change (0 adds one) and what it becomes.</summary>
public sealed record BatchSave<TRequest>(int Id, TRequest Request);

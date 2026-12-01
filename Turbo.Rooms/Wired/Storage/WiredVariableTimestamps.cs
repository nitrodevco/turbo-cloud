namespace Turbo.Rooms.Wired.Storage;

/// <summary>
/// When a variable value was created and last written, in unix milliseconds. A struct: every
/// write of a value replaces its pair.
/// </summary>
public readonly record struct WiredVariableTimestamps(long CreatedAtMs, long UpdatedAtMs);

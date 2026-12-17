using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;

namespace Turbo.Rooms.Wired;

/// <summary>What a Cinematic Speech card does to its viewer's variable when it ends one of these ways.</summary>
internal sealed record WiredSpeechCompletion(
    WiredVariableId VariableId,
    WiredVariableOperationType Operation,
    long Operand,
    WiredSpeechCompletionFlags When
);

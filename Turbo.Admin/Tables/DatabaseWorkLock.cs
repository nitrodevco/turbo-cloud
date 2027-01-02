using System.Threading;

namespace Turbo.Admin.Tables;

/// <summary>
/// The panel does one long piece of work on the database at a time. A backup reads every table as
/// it was at one moment, and the database refuses that of a table rebuilt since.
/// </summary>
internal sealed class DatabaseWorkLock
{
    private int _taken;

    /// <summary>False when other work has it. Whoever takes it calls <see cref="Release"/>.</summary>
    public bool TryTake() => Interlocked.CompareExchange(ref _taken, 1, 0) == 0;

    public void Release() => Volatile.Write(ref _taken, 0);
}

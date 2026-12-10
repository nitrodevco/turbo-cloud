namespace Turbo.Runtime.Jobs;

/// <summary>
/// What a job's work reports through: the step it is on and how many items it has, each item
/// finished, and lines for its log.
/// </summary>
public interface IHostJobProgress
{
    /// <summary>Starts a step of <paramref name="total"/> items, named <paramref name="phase"/>, counting from zero.</summary>
    void Step(string phase, int total);

    /// <summary>Names what the job is on now, keeping the count where it is.</summary>
    void Phase(string phase);

    /// <summary>One item finished; <paramref name="failed"/> counts it as failed too.</summary>
    void Advance(bool failed = false);

    void Log(string line);
}

using Microsoft.Extensions.Options;

namespace Turbo.Tests.Support;

/// <summary>
/// An <see cref="IOptionsMonitor{TOptions}"/> whose value a test sets, as a panel change does to
/// a setting read live: <see cref="Set"/> replaces what <see cref="CurrentValue"/> returns, and
/// tells who listens.
/// </summary>
public sealed class TestOptionsMonitor<T>(T value) : IOptionsMonitor<T>
    where T : class
{
    private Action<T, string?>? _changed;

    public T CurrentValue { get; private set; } = value;

    public T Get(string? name) => CurrentValue;

    public void Set(T value)
    {
        CurrentValue = value;
        _changed?.Invoke(value, null);
    }

    public IDisposable? OnChange(Action<T, string?> listener)
    {
        _changed += listener;

        return new Listener(() => _changed -= listener);
    }

    private sealed class Listener(Action leave) : IDisposable
    {
        public void Dispose() => leave();
    }
}

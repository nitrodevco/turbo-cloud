using System.Reflection;

namespace Turbo.Tests.Support;

/// <summary>
/// A real grain with one method that fails while <see cref="Failing"/>: before it does anything,
/// or, with <see cref="AfterItRan"/>, once it is done, as a call whose answer is lost.
/// </summary>
public class FailingCall : DispatchProxy
{
    private object _real = default!;
    private string _method = default!;

    public bool Failing { get; set; } = true;

    public bool AfterItRan { get; set; }

    public static (T Grain, FailingCall Call) Over<T>(T real, string method)
        where T : class
    {
        var proxy = Create<T, FailingCall>();
        var call = (FailingCall)(object)proxy;

        call._real = real;
        call._method = method;

        return (proxy, call);
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        var failing = Failing && targetMethod!.Name == _method;

        if (failing && !AfterItRan)
            throw new InvalidOperationException($"{_method} is down");

        var answer = targetMethod!.Invoke(_real, args);

        if (!failing)
            return answer;

        ((Task)answer!).GetAwaiter().GetResult();

        throw new TimeoutException($"{_method} ran, its answer was lost");
    }
}

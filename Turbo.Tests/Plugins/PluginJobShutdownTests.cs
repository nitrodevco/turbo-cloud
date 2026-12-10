using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Turbo.Plugins.Sources;
using Turbo.Primitives.Plugins;
using Xunit;

namespace Turbo.Tests.Plugins;

/// <summary>
/// The server stopping waits for a plugin job, as it does for an asset job: an update that is
/// installing is finished or put back before the plugin manager is taken down under it.
/// </summary>
public sealed class PluginJobShutdownTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_server_stopping_cancels_a_plugin_job_and_waits_for_it_to_end()
    {
        using var host = Build();
        await host.StartAsync(Ct);
        var jobs = host.Services.GetRequiredService<PluginJobs>();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var canceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        jobs.Start(PluginJobKind.Update, "fixture", 3, 1, async (progress, token) =>
        {
            using var registration = token.Register(() => canceled.TrySetResult());
            progress.Step("Installing");
            entered.TrySetResult();
#pragma warning disable VSTHRD003 // The test owns the release signal and completes it in finally.
            await release.Task.WaitAsync(Ct);
#pragma warning restore VSTHRD003
            token.ThrowIfCancellationRequested();
            return "done";
        });
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
            var stopping = host.StopAsync(Ct);
            await canceled.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
            stopping.IsCompleted.Should().BeFalse("the job has not ended yet");
            jobs.Running.Should().BeTrue();
            var start = () =>
                jobs.Start(PluginJobKind.Check, "late", 1, 2, (_, _) => Task.FromResult("done"));
            start.Should().Throw<InvalidOperationException>().WithMessage("*stopping*");
            release.TrySetResult();
            await stopping.WaitAsync(TimeSpan.FromSeconds(10), Ct);
            var job = jobs.Current!;
            job.Status.Should().Be(PluginJobStatus.Canceled);
            job.Title.Should().Be("fixture");
            job.Log.Should().Equal("Installing", "Stopped before it finished.");
        }
        finally
        {
            release.TrySetResult();
            await host.StopAsync(Ct).WaitAsync(TimeSpan.FromSeconds(10), Ct);
        }
    }

    [Fact]
    public async Task A_plugin_job_counts_its_steps_and_its_log_ends_with_how_it_ended()
    {
        using var host = Build();
        await host.StartAsync(Ct);
        var jobs = host.Services.GetRequiredService<PluginJobs>();
        var second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = jobs.Start(PluginJobKind.Update, "fixture", 3, 7, async (progress, _) =>
        {
            progress.Step("Asking");
            progress.Step("Downloading");
            progress.Log("12 files");
            second.TrySetResult();
#pragma warning disable VSTHRD003 // The test owns the release signal and completes it in finally.
            await release.Task.WaitAsync(Ct);
#pragma warning restore VSTHRD003
            return "Installed 1.2.0";
        });
        try
        {
            started.Total.Should().Be(3);
            started.Done.Should().Be(0);
            started.PlayerId.Should().Be(7);
            await second.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
            var midway = jobs.Current!;
            midway.Phase.Should().Be("Downloading");
            midway.Done.Should().Be(1);
            midway.Total.Should().Be(3);
            release.TrySetResult();
            while (jobs.Running)
                await Task.Delay(10, Ct);
            var done = jobs.Current!;
            done.Status.Should().Be(PluginJobStatus.Done);
            done.Done.Should().Be(3);
            done.Result.Should().Be("Installed 1.2.0");
            done.Log.Should().Equal("Asking", "Downloading", "12 files", "Installed 1.2.0");
        }
        finally
        {
            release.TrySetResult();
            await host.StopAsync(Ct).WaitAsync(TimeSpan.FromSeconds(10), Ct);
        }
    }

    private static IHost Build()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
        builder.Services.AddSingleton<PluginJobs>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<PluginJobs>());
        return builder.Build();
    }
}

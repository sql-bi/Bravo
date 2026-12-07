using System;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Desktop.Hosting;
using Microsoft.Extensions.Hosting;

namespace Bravo.Desktop.Development;

/// <summary>
/// Throws an unhandled exception at the place that <c>--dev-crash</c> selects on the command line of a
/// development build.
/// </summary>
internal sealed class DevelopmentCrashTrigger(BravoApplicationOptions options, MainFormDispatcher dispatcher)
    : BackgroundService
{
    private static readonly TimeSpan s_windowPollInterval = TimeSpan.FromMilliseconds(100);

    private readonly DevelopmentCrash? _crash = options.Crash;
    private readonly MainFormDispatcher _dispatcher = dispatcher;

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        if (_crash == DevelopmentCrash.Start)
        {
            throw CreateException();
        }

        return base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        switch (_crash)
        {
            case DevelopmentCrash.Window:
                await InvokeOnFormAsync(Post, stoppingToken).ConfigureAwait(false);
                break;

            case DevelopmentCrash.Thread:
                new Thread(() => throw CreateException()) { IsBackground = true }.Start();
                break;

            case DevelopmentCrash.Service:
                // The host has started once the main form is shown, so the service fails while the application
                // runs.
                await InvokeOnFormAsync(static _ => string.Empty, stoppingToken).ConfigureAwait(false);
                throw CreateException();

            case DevelopmentCrash.Unobserved:
                LeaveFaultedTask();
                GC.Collect();
                GC.WaitForPendingFinalizers();
                break;
        }
    }

    private InvalidOperationException CreateException()
    {
        return new InvalidOperationException($"A crash that the command line asked for: {_crash}.");
    }

    // Invokes the callback on the UI thread once the main form has a window handle.
    private async Task InvokeOnFormAsync(Func<nint, string> callback, CancellationToken cancellationToken)
    {
        while (await _dispatcher.InvokeAsync(callback, cancellationToken).ConfigureAwait(false) is null)
        {
            await Task.Delay(s_windowPollInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    // Posts a delegate that throws to the message loop of the UI thread, where the event handlers of the form run.
    // Throwing in the callback itself wouldn't do: the dispatcher returns the exception to the caller.
    private string Post(nint handle)
    {
        Control.FromHandle(handle)!.BeginInvoke(() => throw CreateException());

        return string.Empty;
    }

    // NoInlining keeps the faulted task out of the caller's stack frame, so the garbage collection that follows
    // can finalize it.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void LeaveFaultedTask()
    {
        _ = Task.FromException(CreateException());
    }
}

using System;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Desktop.Shell;
using Microsoft.Extensions.Hosting;

namespace Bravo.Desktop.Development;

/// <summary>
/// Throws an unhandled exception at the place that <c>--dev-crash</c> selects on the command line of a
/// development build.
/// </summary>
internal sealed class DevelopmentCrashTrigger(DevelopmentCrash crash, MainWindowDispatcher dispatcher)
    : BackgroundService
{
    private static readonly TimeSpan s_windowPollInterval = TimeSpan.FromMilliseconds(100);

    private readonly DevelopmentCrash _crash = crash;
    private readonly MainWindowDispatcher _dispatcher = dispatcher;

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
        // Yield, so that the rest of the method does not run on the thread that starts the host.
        await Task.Yield();

        switch (_crash)
        {
            case DevelopmentCrash.Window:
                await RunOnWindowAsync(Post, stoppingToken).ConfigureAwait(false);
                break;

            case DevelopmentCrash.Thread:
                new Thread(() => throw CreateException()) { IsBackground = true }.Start();
                break;

            case DevelopmentCrash.Service:
                // Wait until the main window is shown: the host has started by then, so the service fails while
                // the application is running.
                await RunOnWindowAsync(_ => string.Empty, stoppingToken).ConfigureAwait(false);
                throw CreateException();

            case DevelopmentCrash.Unobserved:
                LeaveFailedTask();
                GC.Collect();
                GC.WaitForPendingFinalizers();
                break;
        }
    }

    private InvalidOperationException CreateException()
    {
        return new InvalidOperationException($"A crash that the command line asked for: {_crash}.");
    }

    /// <summary>
    /// Runs the action on the UI thread, once the main window is shown.
    /// </summary>
    private async Task RunOnWindowAsync(Func<nint, string> action, CancellationToken cancellationToken)
    {
        while (await _dispatcher.RunAsync(action, cancellationToken).ConfigureAwait(false) is null)
        {
            await Task.Delay(s_windowPollInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Posts a delegate that throws to the message loop of the UI thread, where the event handlers of the window
    /// run too.
    /// </summary>
    private string Post(nint handle)
    {
        Control.FromHandle(handle)!.BeginInvoke(() => throw CreateException());
        return string.Empty;
    }

    // NoInlining keeps the faulted task out of the stack frame of the caller, so that the garbage collection that
    // follows can finalize it.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void LeaveFailedTask()
    {
        _ = Task.FromException(CreateException());
    }
}

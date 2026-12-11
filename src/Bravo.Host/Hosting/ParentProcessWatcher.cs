using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Bravo.Host.Hosting;

/// <summary>
/// Stops the host when standard input closes. The process that started the host holds the other end of that pipe
/// for as long as it runs, so the host also stops when that process is killed.
/// </summary>
internal sealed class ParentProcessWatcher(IHostApplicationLifetime lifetime) : BackgroundService
{
    public static bool IsEnabled(IConfiguration configuration)
    {
        return configuration.GetValue("stop-on-stdin-close", false);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // A read on standard input can't be canceled, so it runs on its own thread. WaitAsync lets the host stop
        // for another reason without waiting for that read.
        var standardInputClosed = Task.Factory.StartNew(
            WaitForStandardInputToClose,
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
        await standardInputClosed.WaitAsync(stoppingToken);

        lifetime.StopApplication();
    }

    private static void WaitForStandardInputToClose()
    {
        using var standardInput = Console.OpenStandardInput();
        standardInput.CopyTo(Stream.Null);
    }
}

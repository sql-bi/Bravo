using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Desktop;

namespace Bravo.Core.Startup;

internal sealed class StartupReportProvider(StartupQueue startups, DesktopReportProvider reportProvider)
{
    private readonly DesktopReportProvider _reportProvider = reportProvider;
    private readonly StartupQueue _startups = startups;

    /// <summary>
    /// Waits for the next start of Bravo and finds its report. If the call is canceled, the start stays in the queue.
    /// </summary>
    public async Task<StartupResult> GetNextAsync(CancellationToken cancellationToken)
    {
        var arguments = await _startups.DequeueAsync(cancellationToken);
        try
        {
            var result = await FindReportAsync(arguments, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The page is reloading. Keep the arguments for its next call, or the user's click would be lost.
            _startups.Enqueue(arguments);

            throw;
        }
    }

    private async Task<StartupResult> FindReportAsync(
        CommandLineArguments arguments,
        CancellationToken cancellationToken)
    {
        if (arguments.Server is null || arguments.Database is null)
        {
            return new StartupResult(Report: null, arguments.Error);
        }

        // The server is enough to identify the report, because each Power BI Desktop engine hosts a single model.
        var result = await _reportProvider.FindReportAsync(arguments.Server, cancellationToken);
        var report = result.IsSuccess ? result.Value : null;
        // The page shows a single problem, so a report that can't be opened takes precedence over invalid arguments.
        var error = result.Error ?? arguments.Error;

        return new StartupResult(report, error);
    }
}

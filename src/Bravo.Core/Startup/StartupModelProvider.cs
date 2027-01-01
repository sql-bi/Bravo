using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.AnalysisServices.Servers;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.PowerBI.Service;

namespace Bravo.Core.Startup;

/// <summary>
/// Finds the model that each start of Bravo asks for.
/// </summary>
internal sealed class StartupModelProvider(
    StartupQueue startups,
    DesktopReportProvider reportProvider,
    AnalysisServicesModelProvider serverModelProvider)
{
    // Power BI Desktop uses this scheme when it passes the ID of a semantic model.
    private const string ServicePrefix = "pbiazure://";

    // Power BI Desktop uses this one when it passes the name instead.
    private const string WorkspacePrefix = "powerbi://";

    private readonly DesktopReportProvider _reportProvider = reportProvider;
    private readonly AnalysisServicesModelProvider _serverModelProvider = serverModelProvider;
    private readonly StartupQueue _startups = startups;

    /// <summary>
    /// Waits for the next start of Bravo and finds its model. If the call is canceled, the start stays in the queue.
    /// </summary>
    public async Task<StartupResult> GetNextAsync(CancellationToken cancellationToken)
    {
        var request = await _startups.DequeueAsync(cancellationToken);
        var result = FindModel(request);
        if (cancellationToken.IsCancellationRequested)
        {
            // The page is reloading. Keep the request for its next call, or the user's click would be lost.
            _startups.Enqueue(request);
            cancellationToken.ThrowIfCancellationRequested();
        }

        return result;
    }

    private StartupResult FindModel(StartupRequest request)
    {
        var arguments = request.Arguments;
        var result = arguments is { Server: { } server, Database: { } database }
            ? FindModel(server, database, request.ReportName)
            : new StartupResult();

        // The page shows a single problem, so a model that can't open takes precedence over invalid arguments.
        return result with { Error = result.Error ?? arguments.Error };
    }

    private StartupResult FindModel(string server, string database, string? reportName)
    {
        // The server is enough to identify the report, because each Power BI Desktop engine hosts a single model.
        if (_reportProvider.FindReport(server) is { } report)
        {
            return new StartupResult { Report = report };
        }

        // The page opens the semantic model, because the user may have to sign in first. Bravo ignores the host name in
        // the address and calls only the cloud of the signed-in account.
        if (server.StartsWith(ServicePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return new StartupResult { SemanticModelId = database };
        }

        if (server.StartsWith(WorkspacePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return ServiceSemanticModelName.TryCreate(server, database, out var name)
                ? new StartupResult { SemanticModelName = name }
                : new StartupResult { Error = StartupErrors.InvalidWorkspaceAddress };
        }

        var serverModel = AnalysisServicesModel.Create(server, database, reportName);
        _serverModelProvider.Add(serverModel);

        return new StartupResult { ServerModel = serverModel };
    }
}

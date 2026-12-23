using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Threading;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// Connects to the Analysis Services engines that the instances of Power BI Desktop start.
/// </summary>
internal sealed class DesktopEngineClient
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(2);

    // The client library waits forever for an engine that stops answering after the sign-in. With one request at a time,
    // such an engine never blocks more than one thread.
    private readonly WorkDispatcher<string, string[]> _requests = new();

    public async Task<Result<string[], DesktopReportException>> GetDatabaseNamesAsync(
        string server,
        CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            // The client library has no asynchronous methods.
            var request = _requests.ScheduleAsync(server, server => Task.Run(() => GetDatabaseNames(server)));

            return await request.WaitAsync(s_timeout, cancellationToken);
        }
        // The library doesn't document the exceptions that it throws.
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return DesktopReportException.ConnectionFailed(server, exception);
        }
    }

    private static string[] GetDatabaseNames(string server)
    {
        // This timeout only covers the connection and the sign-in.
        var connectionString = $"Data Source={server};Connect Timeout={s_timeout.TotalSeconds}";
        using var connection = new Server();
        connection.Connect(connectionString);

        return [.. connection.Databases.Cast<Database>().Select(database => database.Name)];
    }
}

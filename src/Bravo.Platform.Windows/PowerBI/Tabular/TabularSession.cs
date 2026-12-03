using Bravo.Core.PowerBI.Tabular;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Platform.Windows.PowerBI.Tabular;

/// <summary>
/// A session on a database of a connected <see cref="Server"/>, which it disconnects when it is disposed.
/// </summary>
internal sealed class TabularSession(Server server, Database database) : ITabularSession
{
    private readonly Server _server = server;

    public Database Database { get; } = database;

    public void Dispose()
    {
        _server.Dispose();
    }
}

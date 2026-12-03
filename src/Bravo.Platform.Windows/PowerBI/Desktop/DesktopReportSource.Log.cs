using System;
using Microsoft.Extensions.Logging;

namespace Bravo.Platform.Windows.PowerBI.Desktop;

public sealed partial class DesktopReportSource
{
    // Information, not Warning: the record is written at every poll of the web UI for as long as the engine
    // fails, and a warning also goes to the Windows Event Log.
    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "The Analysis Services engine of Power BI Desktop on port {Port} could not be read: its report is listed with the connection mode UnsupportedConnectionException.")]
    private partial void LogEngineNotRead(Exception exception, int port);
}

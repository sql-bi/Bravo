using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.NetworkManagement.IpHelper;
using Windows.Win32.System.Diagnostics.ToolHelp;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Bravo.Platform.Windows.PowerBIDesktop;

/// <summary>
/// Represents a running instance of Power BI Desktop, with its process, the report that it has open, and the
/// Analysis Services instance that holds the report's model.
/// </summary>
public sealed record PowerBIDesktopInstance
{
    private const string ProcessName = "PBIDesktop";
    private const string AnalysisServicesFileName = "msmdsrv.exe";
    private const int MaxTcpTableReadAttempts = 5;

    // The window title is the report name alone when saving to OneDrive and SharePoint is on. Otherwise the report
    // name is followed by a separator, which depends on the language, and the product name.
    private static readonly ImmutableArray<string> s_titleSuffixes =
    [
        " - Power BI Desktop", // hyphen-minus
        " \u2013 Power BI Desktop", // en dash
        " \u2014 Power BI Desktop", // em dash
        "\u2013Power BI Desktop", // en dash without spaces
        "\u00A0\u2014 Power BI Desktop", // no-break space and em dash
    ];

    /// <summary>
    /// Gets the ID of the Power BI Desktop process.
    /// </summary>
    public required int ProcessId { get; init; }

    /// <summary>
    /// Gets the name of the open report, which is read from the main window title, or <see langword="null"/> if
    /// the process has no main window with a title yet.
    /// </summary>
    public string? ReportName { get; init; }

    /// <summary>
    /// Gets the ID of the Analysis Services process that Power BI Desktop started, or <see langword="null"/> if it
    /// hasn't started one yet or has started more than one.
    /// </summary>
    /// <remarks>
    /// Power BI Desktop also starts an Analysis Services instance for a report with a live connection. That
    /// instance has no database.
    /// </remarks>
    public int? AnalysisServicesProcessId { get; init; }

    /// <summary>
    /// Gets the loopback endpoint on which the Analysis Services instance listens, or <see langword="null"/> if it
    /// doesn't listen yet. If the instance listens on both loopback addresses, the endpoint is the IPv4 one.
    /// </summary>
    public IPEndPoint? AnalysisServicesEndPoint { get; init; }

    /// <summary>
    /// Gets the running instances of Power BI Desktop in the caller's Windows session.
    /// </summary>
    /// <remarks>
    /// Each call reads the processes, the TCP listeners, and the window titles again.
    /// </remarks>
    /// <exception cref="Win32Exception">Windows couldn't list the processes or the TCP listeners.</exception>
    /// <exception cref="InvalidOperationException">
    /// Windows couldn't take a process snapshot. The inner exception is a <see cref="Win32Exception"/>.
    /// </exception>
    public static PowerBIDesktopInstance[] GetInstances()
    {
        return GetInstances(ProcessName);
    }

    // A test passes its own process name. The test process has no Analysis Services child.
    internal static PowerBIDesktopInstance[] GetInstances(string processName)
    {
        var processIds = GetProcessIds(processName, GetCurrentSessionId());
        if (processIds.Count == 0)
        {
            return [];
        }

        return Create(processIds, GetProcessesByFileName(AnalysisServicesFileName), GetTcpListeners(), GetMainWindowTitles(processIds));
    }

    /// <summary>
    /// Creates an instance for each specified Power BI Desktop process, with its Analysis Services child process, the
    /// endpoint on which the child listens, and the report name in its main window title.
    /// </summary>
    internal static PowerBIDesktopInstance[] Create(
        IEnumerable<int> processIds,
        IReadOnlyList<(int ProcessId, int ParentProcessId)> analysisServicesProcesses,
        IReadOnlyList<(int ProcessId, IPEndPoint EndPoint)> tcpListeners,
        IReadOnlyDictionary<int, string> mainWindowTitles)
    {
        return [.. processIds.Select(processId =>
        {
            // Power BI Desktop starts one Analysis Services instance. If it has more than one child, it's unknown
            // which one holds the model.
            var children = analysisServicesProcesses.Where(process => process.ParentProcessId == processId).Take(2).ToList();
            int? analysisServicesProcessId = children.Count == 1 ? children[0].ProcessId : null;

            return new PowerBIDesktopInstance
            {
                ProcessId = processId,
                ReportName = GetReportName(mainWindowTitles.GetValueOrDefault(processId)),
                AnalysisServicesProcessId = analysisServicesProcessId,
                AnalysisServicesEndPoint = analysisServicesProcessId is { } id ? GetLoopbackEndPoint(tcpListeners, id) : null,
            };
        })];
    }

    /// <summary>
    /// Returns the server name of the Analysis Services instance that listens on the specified endpoint, such as
    /// <c>localhost:51000</c>, which is the name that Power BI Desktop gives an external tool.
    /// </summary>
    internal static string GetServerName(IPEndPoint endPoint)
    {
        return string.Create(CultureInfo.InvariantCulture, $"localhost:{endPoint.Port}");
    }

    /// <summary>
    /// Returns the data source of a connection to the Analysis Services instance that listens on the specified
    /// endpoint: the address and the port for an IPv4 endpoint, and the server name otherwise.
    /// </summary>
    internal static string GetDataSource(IPEndPoint endPoint)
    {
        // The name localhost resolves to ::1 first, and if the instance doesn't listen on ::1, Windows takes about two
        // seconds to refuse the connection, which counts against the connect timeout.
        return endPoint.AddressFamily == AddressFamily.InterNetwork ? endPoint.ToString() : GetServerName(endPoint);
    }

    /// <summary>
    /// Returns the report name in a main window title, which is the title without the product name that can follow
    /// the report name.
    /// </summary>
    /// <returns><see langword="null"/> if the title is <see langword="null"/>, empty, or white space.</returns>
    internal static string? GetReportName(string? windowTitle)
    {
        if (string.IsNullOrWhiteSpace(windowTitle))
        {
            return null;
        }

        var title = windowTitle.Trim();
        foreach (var suffix in s_titleSuffixes)
        {
            // Remove only the last suffix, so a report name that contains a suffix keeps it. A report name that ends
            // with a suffix can't be told apart from a name followed by the suffix.
            var index = title.LastIndexOf(suffix, StringComparison.Ordinal);
            if (index > 0 && IsEndOfTitle(title.AsSpan(index + suffix.Length)))
            {
                return title[..index];
            }
        }

        return title;
    }

    internal static HashSet<int> GetProcessIds(string processName, int sessionId)
    {
        // Process.GetProcessesByName reads the session of every process from one system snapshot and opens no
        // process, so it also lists a Power BI Desktop that runs elevated. On a Remote Desktop Session Host, other
        // users' instances run in other sessions.
        var processIds = new HashSet<int>();
        foreach (var process in Process.GetProcessesByName(processName))
        {
            using (process)
            {
                if (process.SessionId == sessionId)
                {
                    processIds.Add(process.Id);
                }
            }
        }

        return processIds;
    }

    /// <summary>
    /// Returns the ID and the parent process ID of every process whose executable has the specified file name.
    /// </summary>
    /// <remarks>
    /// A Toolhelp snapshot gives the parent process ID of every process in one call, and it opens no process
    /// (https://learn.microsoft.com/windows/win32/procthread/process-handles-and-identifiers).
    /// </remarks>
    internal static unsafe List<(int ProcessId, int ParentProcessId)> GetProcessesByFileName(string fileName)
    {
        using var snapshot = PInvoke.CreateToolhelp32Snapshot_SafeHandle(CREATE_TOOLHELP_SNAPSHOT_FLAGS.TH32CS_SNAPPROCESS, 0);
        if (snapshot.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        var processes = new List<(int, int)>();
        var entry = new PROCESSENTRY32W { dwSize = (uint)sizeof(PROCESSENTRY32W) };
        for (var found = PInvoke.Process32FirstW(snapshot, ref entry); found; found = PInvoke.Process32NextW(snapshot, ref entry))
        {
            if (entry.szExeFile.AsReadOnlySpan().SliceAtNull().Equals(fileName, StringComparison.OrdinalIgnoreCase))
            {
                processes.Add(((int)entry.th32ProcessID, (int)entry.th32ParentProcessID));
            }
        }

        var error = Marshal.GetLastPInvokeError();
        if (error != (int)WIN32_ERROR.ERROR_NO_MORE_FILES)
        {
            throw new Win32Exception(error);
        }

        return processes;
    }

    /// <summary>
    /// Returns the IPv4 and IPv6 TCP endpoints on which processes on this computer listen.
    /// </summary>
    internal static unsafe List<(int ProcessId, IPEndPoint EndPoint)> GetTcpListeners()
    {
        var listeners = new List<(int, IPEndPoint)>();

        var table = ReadTcpTable(AddressFamily.InterNetwork);
        fixed (byte* buffer = table)
        {
            if (buffer is not null)
            {
                ref var ipv4 = ref *(MIB_TCPTABLE_OWNER_PID*)buffer;
                foreach (ref readonly var row in ipv4.table.AsSpan((int)ipv4.dwNumEntries))
                {
                    listeners.Add(((int)row.dwOwningPid, new IPEndPoint(row.dwLocalAddr, GetPort(row.dwLocalPort))));
                }
            }
        }

        if (!Socket.OSSupportsIPv6)
        {
            return listeners;
        }

        table = ReadTcpTable(AddressFamily.InterNetworkV6);
        fixed (byte* buffer = table)
        {
            if (buffer is not null)
            {
                ref var ipv6 = ref *(MIB_TCP6TABLE_OWNER_PID*)buffer;
                foreach (ref readonly var row in ipv6.table.AsSpan((int)ipv6.dwNumEntries))
                {
                    var address = new IPAddress(row.ucLocalAddr.AsReadOnlySpan());
                    listeners.Add(((int)row.dwOwningPid, new IPEndPoint(address, GetPort(row.dwLocalPort))));
                }
            }
        }

        return listeners;
    }

    /// <summary>
    /// Returns the main window title of each specified process that has a main window.
    /// </summary>
    internal static Dictionary<int, string> GetMainWindowTitles(HashSet<int> processIds)
    {
        // The main window is the first top-level window of the process, in Z order, that is visible, has no owner,
        // and has a title. Process.MainWindowTitle takes the first visible window without an owner even if it has
        // no title, so a window without a title above the main window would leave the report without a name.
        var titles = new Dictionary<int, string>();
        _ = PInvoke.EnumWindows(
            (window, parameter) =>
            {
                _ = PInvoke.GetWindowThreadProcessId(window, out var windowProcessId);
                var processId = (int)windowProcessId;
                if (processIds.Contains(processId) && !titles.ContainsKey(processId) && IsMainWindow(window)
                    && GetWindowText(window) is { Length: > 0 } title)
                {
                    titles.Add(processId, title);
                }

                return true;
            },
            default);

        return titles;
    }

    private static bool IsEndOfTitle(ReadOnlySpan<char> afterSuffix)
    {
        // The Report Server edition follows the product name with its release, as in "Power BI Desktop
        // (September 2025)":
        // https://learn.microsoft.com/power-bi/report-server/install-powerbi-desktop#verify-youre-using-the-correct-version
        return afterSuffix.IsEmpty || (afterSuffix.StartsWith(" (", StringComparison.Ordinal) && afterSuffix.EndsWith(')'));
    }

    private static int GetCurrentSessionId()
    {
        // Process.SessionId would take a snapshot of every process on the computer.
        if (!PInvoke.ProcessIdToSessionId((uint)Environment.ProcessId, out var sessionId))
        {
            throw new Win32Exception();
        }

        return (int)sessionId;
    }

    private static IPEndPoint? GetLoopbackEndPoint(IReadOnlyList<(int ProcessId, IPEndPoint EndPoint)> tcpListeners, int processId)
    {
        // Prefer the IPv4 endpoint, which PowerBIDesktopReportSource connects to by address, and then the lowest
        // port, so that every read gives the same endpoint.
        return tcpListeners
            .Where(listener => listener.ProcessId == processId && IPAddress.IsLoopback(listener.EndPoint.Address))
            .Select(listener => listener.EndPoint)
            .OrderBy(endPoint => endPoint.AddressFamily == AddressFamily.InterNetwork ? 0 : 1)
            .ThenBy(endPoint => endPoint.Port)
            .FirstOrDefault();
    }

    private static byte[] ReadTcpTable(AddressFamily addressFamily)
    {
        // TCP_TABLE_OWNER_PID_LISTENER returns only listening sockets, so the state isn't read. Some Windows builds
        // report a listening socket in another state (https://github.com/dotnet/runtime/issues/136672).
        // GetExtendedTcpTable returns ERROR_INSUFFICIENT_BUFFER with the size it needs, which grows if sockets are
        // opened between two calls. Give up after a few attempts, so that a table that keeps growing can't hold the
        // request.
        var table = Array.Empty<byte>();
        var size = 0u;
        var error = WIN32_ERROR.ERROR_INSUFFICIENT_BUFFER;
        for (var attempt = 0; attempt < MaxTcpTableReadAttempts; attempt++)
        {
            error = (WIN32_ERROR)PInvoke.GetExtendedTcpTable(
                table,
                ref size,
                bOrder: false,
                (uint)addressFamily,
                TCP_TABLE_CLASS.TCP_TABLE_OWNER_PID_LISTENER,
                Reserved: 0);

            switch (error)
            {
                case WIN32_ERROR.NO_ERROR:
                    return table;
                case WIN32_ERROR.ERROR_NO_DATA:
                    return [];
                case WIN32_ERROR.ERROR_INSUFFICIENT_BUFFER:
                    table = new byte[size];
                    break;
                default:
                    throw new Win32Exception((int)error);
            }
        }

        throw new Win32Exception((int)error);
    }

    private static int GetPort(uint localPort)
    {
        // The port is in the low 16 bits, in network byte order.
        return (ushort)IPAddress.NetworkToHostOrder((short)localPort);
    }

    private static bool IsMainWindow(HWND window)
    {
        return PInvoke.IsWindowVisible(window) && PInvoke.GetWindow(window, GET_WINDOW_CMD.GW_OWNER) == HWND.Null;
    }

    private static string GetWindowText(HWND window)
    {
        // For a window that belongs to another process, GetWindowText reads the stored title and doesn't send
        // WM_GETTEXT, so a Power BI Desktop that doesn't respond can't block the list
        // (https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-getwindowtextw#remarks).
        var length = PInvoke.GetWindowTextLength(window);
        if (length <= 0)
        {
            return string.Empty;
        }

        // One more character for the null terminator that GetWindowText writes.
        var buffer = new char[length + 1];
        var copied = PInvoke.GetWindowText(window, buffer);

        return new string(buffer, 0, copied);
    }
}

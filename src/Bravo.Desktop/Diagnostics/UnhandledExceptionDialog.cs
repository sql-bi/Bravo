using System;
using System.Globalization;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Core.Hosting;
using Bravo.Desktop.Hosting;
using Bravo.Desktop.Telemetry;
using Bravo.Platform.Windows.Browser;

namespace Bravo.Desktop.Diagnostics;

/// <summary>
/// The task dialog that the application shows for an unhandled exception, before the process ends.
/// </summary>
/// <remarks>
/// The dialog says that the application needs to close, and shows what support needs first, because users send
/// a screenshot of it. Its buttons copy the details and open a GitHub bug report. The texts follow the Windows
/// guidelines for error messages: https://learn.microsoft.com/windows/win32/uxguide/mess-error.
/// </remarks>
internal static class UnhandledExceptionDialog
{
    /// <summary>
    /// The maximum length of a line of the exception message in the dialog. A longer line ends with an ellipsis.
    /// Copy details copies it whole.
    /// </summary>
    public const int MaxLineLength = 300;

    // The number of lines of the exception message that the dialog shows. A message can contain a whole query.
    private const int MaxMessageLines = 3;

    // The bug report form of the repository, .github/ISSUE_TEMPLATE/bug_report.yml, with the labels of that
    // template. CreateIssueAddress fills in the fields application-version and logs by their IDs, so a field
    // that is renamed in the template must be renamed there too.
    private const string IssueFormAddress =
        "https://github.com/sql-bi/Bravo/issues/new?labels=bug%2Cuntriaged&template=bug_report.yml";

    private const char Ellipsis = '…';

    // The time that the dialog can take to open, which includes formatting the exception with the debug symbols.
    private static readonly TimeSpan s_openTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Shows the dialog for an exception until the user closes it.
    /// </summary>
    /// <param name="exception">The exception. The dialog removes the personal data from its texts.</param>
    /// <param name="time">The time of the crash.</param>
    /// <param name="traceId">The trace ID of the crash's log record.</param>
    /// <param name="logFileName">The name of the log file of the run, or <see langword="null"/>.</param>
    /// <param name="configure">Changes the page before it's shown. A test uses it to close the dialog.</param>
    public static void Show(
        Exception exception,
        DateTimeOffset time,
        string traceId,
        string? logFileName,
        Action<TaskDialogPage>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(exception);

        // The exception can be unhandled on any thread, and the clipboard requires an STA thread, so the dialog
        // gets a thread of its own. An exception that left that thread would be a second unhandled exception,
        // which waits forever for the first one, so the thread catches it and this thread throws it.
        ExceptionDispatchInfo? failure = null;
        var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                var page = CreatePage(exception, time, traceId, logFileName);
                page.Created += (_, _) => opened.TrySetResult();
                configure?.Invoke(page);
                _ = TaskDialog.ShowDialog(page);
            }
            catch (Exception dialogException)
            {
                failure = ExceptionDispatchInfo.Capture(dialogException);
            }
            finally
            {
                opened.TrySetResult();
            }
        })
        {
            IsBackground = true,
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        // The runtime raises the unhandled exception event before the crashing thread unwinds, so that thread
        // still holds its locks, and the dialog thread can block on one of them. The wait for the dialog to open
        // therefore has a limit. Once the dialog is open, it stays open until the user closes it.
        var isOpened = opened.Task.Wait(s_openTimeout);
        if (isOpened)
        {
            thread.Join();
        }

        if (!isOpened || failure is not null)
        {
            ShowMessage(exception);
        }

        failure?.Throw();
    }

    /// <summary>
    /// Creates the text of the dialog, which a screenshot shows: the first lines of the exception message with
    /// the name of the exception type, then the summary.
    /// </summary>
    internal static string CreateText(string exceptionType, string message, string summary)
    {
        var shortMessage = ShortenMessage(message);
        var error = shortMessage.Length == 0 ? exceptionType : $"{shortMessage} ({exceptionType})";

        return error + Environment.NewLine + Environment.NewLine + summary;
    }

    /// <summary>
    /// Creates the lines that identify the crash: the version, the time in UTC, the trace ID, which finds the
    /// crash in the log file, and the name of the log file.
    /// </summary>
    internal static string CreateSummary(string version, DateTimeOffset time, string traceId, string? logFileName)
    {
        string[] lines =
        [
            $"Version: {version}",
            string.Create(CultureInfo.InvariantCulture, $"Time: {time.UtcDateTime:yyyy-MM-dd HH:mm:ss} UTC"),
            $"Trace ID: {traceId}",
            $"Log file: {logFileName ?? "none"}",
        ];

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// Creates the text that Copy details puts on the clipboard: the product name, the summary, and the whole
    /// exception text.
    /// </summary>
    internal static string CreateCopiedText(string summary, string exceptionText)
    {
        string[] lines = [BravoHostEnvironment.ProductName, summary, string.Empty, exceptionText];

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// Creates the address of the GitHub bug report form, with the version and the trace ID filled in.
    /// </summary>
    /// <remarks>
    /// The address becomes public with the issue, so it contains nothing from the exception. The user pastes
    /// the details.
    /// </remarks>
    internal static Uri CreateIssueAddress(string version, string traceId)
    {
        return new Uri(
            $"{IssueFormAddress}&application-version={Uri.EscapeDataString(version)}"
            + $"&logs={Uri.EscapeDataString($"Trace ID: {traceId}")}");
    }

    private static TaskDialogPage CreatePage(Exception exception, DateTimeOffset time, string traceId, string? logFileName)
    {
        // The user can paste the details into a public GitHub issue, so they contain no personal data.
        var redactor = PersonalDataRedactor.Create();
        var version = BravoApplication.GetApplicationVersion(typeof(UnhandledExceptionDialog).Assembly);
        var summary = CreateSummary(version, time, traceId, logFileName);
        var copiedText = CreateCopiedText(summary, redactor.Redact(exception.ToString()));
        var issueAddress = CreateIssueAddress(version, traceId);

        // These buttons don't close the dialog, so the user can select both of them.
        var copyDetails = new TaskDialogButton("&Copy details") { AllowCloseDialog = false };
        var reportIssue = new TaskDialogButton("&Report on GitHub") { AllowCloseDialog = false };
        var close = TaskDialogButton.Close;
        var footnote = new TaskDialogFootnote("The details contain no user or computer names.");

        // Windows Forms passes an exception of a task dialog event handler to Application.OnThreadException,
        // whatever the unhandled exception mode, and shows its own dialog that lets the user continue. Both
        // handlers therefore catch the failures that they can expect.
        var browserLauncher = new DefaultBrowserLauncher();
        copyDetails.Click += (_, _) => footnote.Text = Try(() => Clipboard.SetText(copiedText))
            ? "The details were copied to the clipboard."
            : "The details couldn't be copied. Try again.";
        reportIssue.Click += (_, _) => Try(() => browserLauncher.Open(issueAddress));

        return new TaskDialogPage
        {
            Caption = BravoHostEnvironment.ProductName,
            Heading = $"{BravoHostEnvironment.ProductName} ran into a problem and needs to close",
            Icon = TaskDialogIcon.Error,
            Text = CreateText(exception.GetType().Name, redactor.Redact(exception.Message), summary),
            Footnote = footnote,
            Buttons = { copyDetails, reportIssue, close },
            DefaultButton = close,
            AllowCancel = true,

            // Windows then makes the dialog wider, up to a limit of its own, so fewer lines wrap. A line that is
            // still too long ends with an ellipsis.
            SizeToContent = true,
        };
    }

    // Shows a message box when the dialog can't be shown, for example because the exception can't be formatted.
    // It names only the type of the exception, which can't fail.
    private static void ShowMessage(Exception exception)
    {
        _ = MessageBox.Show(
            $"{BravoHostEnvironment.ProductName} ran into a problem and needs to close."
                + Environment.NewLine
                + Environment.NewLine
                + exception.GetType().FullName,
            BravoHostEnvironment.ProductName,
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }

    // Returns the first lines of the message, with an ellipsis if it has more.
    private static string ShortenMessage(string message)
    {
        var lines = message.ReplaceLineEndings("\n").Split('\n');
        var shown = string.Join(Environment.NewLine, lines.Take(MaxMessageLines).Select(ShortenLine));

        return lines.Length > MaxMessageLines && !shown.EndsWith(Ellipsis) ? shown + Ellipsis : shown;
    }

    private static string ShortenLine(string line)
    {
        if (line.Length <= MaxLineLength)
        {
            return line;
        }

        // Don't cut between the two characters of a surrogate pair.
        var length = char.IsHighSurrogate(line[MaxLineLength - 1]) ? MaxLineLength - 1 : MaxLineLength;

        return line[..length] + Ellipsis;
    }

    // Runs an action that can fail for a reason outside the application: another program has the clipboard
    // open, or the browser doesn't start. The dialog stays open, so the user can try again.
    private static bool Try(Action action)
    {
        try
        {
            action();

            return true;
        }
        catch (ExternalException)
        {
            return false;
        }
    }
}

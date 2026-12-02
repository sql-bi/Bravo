using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Core.Browser;
using Bravo.Desktop.Telemetry;

namespace Bravo.Desktop.Diagnostics;

/// <summary>
/// The task dialog of the crash reporter.
/// </summary>
/// <remarks>
/// It tells the user that the application closed because of an error, and shows what support needs first without
/// expanding anything, because users send a screenshot of the dialog. Its buttons open a GitHub bug report, copy
/// the details and open the folder of the crash report.
/// </remarks>
internal static class CrashReportDialog
{
    /// <summary>
    /// The number of lines of the exception text that the expanded details show.
    /// </summary>
    /// <remarks>
    /// A task dialog does not scroll; Copy details copies all the lines.
    /// </remarks>
    public const int MaxDetailLines = 20;

    /// <summary>
    /// The number of lines of the exception message that the dialog text shows.
    /// </summary>
    /// <remarks>
    /// A message can be long: it can contain a whole query.
    /// </remarks>
    public const int MaxMessageLines = 3;

    /// <summary>
    /// The maximum length of a line in the dialog.
    /// </summary>
    /// <remarks>
    /// A longer line is truncated with an ellipsis; Copy details copies it whole.
    /// </remarks>
    public const int MaxLineLength = 300;

    // The bug report form of the repository, .github/ISSUE_TEMPLATE/bug_report.yml, with the labels of that
    // template. CreateIssueAddress fills in the fields application-version and logs by their ids: a field that is
    // renamed in the template must be renamed in CreateIssueAddress too.
    private const string IssueFormAddress =
        "https://github.com/sql-bi/Bravo/issues/new?labels=bug%2Cuntriaged&template=bug_report.yml";

    private const char Ellipsis = '…';

    private const string SendingStatus = "Sending with the telemetry…";

    public static void Show(
        CrashReport report,
        string reportPath,
        IBrowserLauncher browserLauncher,
        CrashReportSubmission submission)
    {
        var reportName = Path.GetFileName(reportPath);

        // The footnote has two lines: the telemetry status of the crash, then the result of Copy details.
        var status = DescribeMode(submission.Mode);
        string? copied = null;
        var footnote = new TaskDialogFootnote(CreateFootnote(status, copied));

        void UpdateFootnote()
        {
            footnote.Text = CreateFootnote(status, copied);
        }

        void ShowStatus(string text)
        {
            status = text;
            UpdateFootnote();
        }

        // These buttons do not close the dialog, so the user can use several of them: for example, open the bug
        // report and then copy the details.
        var send = new TaskDialogButton("&Send") { AllowCloseDialog = false };
        var reportIssue = new TaskDialogButton("&Report on GitHub") { AllowCloseDialog = false };
        var copyDetails = new TaskDialogButton("&Copy details") { AllowCloseDialog = false };
        var openFolder = new TaskDialogButton("&Open folder") { AllowCloseDialog = false };
        var close = TaskDialogButton.Close;

        var issueAddress = CreateIssueAddress(report);
        reportIssue.Click += (_, _) => Try(() => browserLauncher.Open(issueAddress));
        var copiedText = CreateCopiedText(report, reportName);
        copyDetails.Click += (_, _) =>
        {
            copied = Try(() => Clipboard.SetText(copiedText))
                ? "The details are in the clipboard."
                : "The details could not be copied: try again.";
            UpdateFootnote();
        };
        openFolder.Click += (_, _) => Try(() => ShowInFolder(reportPath));

        Task SendCrashAsync()
        {
            return SendAsync(send, submission.SendAsync, ShowStatus);
        }

        send.Click += async (_, _) => await SendCrashAsync().ConfigureAwait(true);

        var page = new TaskDialogPage
        {
            Text = CreateText(report),
            Expander = new TaskDialogExpander(CreateDetails(report, reportName))
            {
                CollapsedButtonText = "Show details",
                ExpandedButtonText = "Hide details",
                Position = TaskDialogExpanderPosition.AfterText,
            },
            Footnote = footnote,
            Buttons = { reportIssue, copyDetails, openFolder, close },
            DefaultButton = close,
        };
        if (submission.Mode == CrashReportSubmissionMode.OnRequest)
        {
            page.Buttons.Insert(0, send);
        }
        else if (submission.Mode == CrashReportSubmissionMode.Automatic)
        {
            page.Created += async (_, _) => await SendCrashAsync().ConfigureAwait(true);
        }

        // The awaits in the handlers above resume on this thread through its SynchronizationContext, which posts to
        // the message loop that the dialog runs. The context is never disposed: a send that completes while the
        // reporter exits would otherwise post to a context that is being disposed.
        if (SynchronizationContext.Current is null)
        {
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        }

        ShowPage(page);
    }

    public static void ShowUnreadable(string reportPath)
    {
        ShowPage(new TaskDialogPage
        {
            Text = $"Its report cannot be read: {reportPath}",
            Buttons = { TaskDialogButton.Close },
        });
    }

    /// <summary>
    /// Creates the main text of the dialog, which is what a screenshot of the dialog shows: the exception message
    /// with the short name of the exception type, the version, the time in UTC, and the trace ID, which finds the
    /// crash in the log file.
    /// </summary>
    internal static string CreateText(CrashReport report)
    {
        // The full name of a generic type ends with its type arguments in brackets, and their assembly-qualified
        // names contain dots too: cut them off before taking the last segment.
        var type = report.Exception.Type.Split('[')[0];
        var shortType = type[(type.LastIndexOf('.') + 1)..];
        string[] lines =
        [
            $"{Shorten(report.Exception.Message)} ({shortType})",
            string.Empty,
            $"Version: {report.Version}",
            FormatTime(report),
            $"Trace ID: {report.Trace ?? "none"}",
        ];
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// Sends the crash and shows the outcome in the footnote.
    /// </summary>
    /// <remarks>
    /// The Send button stays disabled whatever the outcome, because <see cref="CrashReportSubmission.SendAsync"/>
    /// sends only once. <paramref name="sendCrash"/> must return a task that never faults. The method resumes on
    /// the UI thread of the dialog.
    /// </remarks>
    internal static async Task SendAsync(
        TaskDialogButton send,
        Func<Task<TelemetryDelivery>> sendCrash,
        Action<string> showStatus)
    {
        send.Enabled = false;
        showStatus(SendingStatus);
        var delivery = await sendCrash().ConfigureAwait(true);
        showStatus(DescribeDelivery(delivery));
    }

    /// <summary>
    /// Returns the telemetry status that the footnote shows before any send.
    /// </summary>
    internal static string DescribeMode(CrashReportSubmissionMode mode)
    {
        return mode switch
        {
            CrashReportSubmissionMode.NoTelemetry => "Not sent: this build has no telemetry.",
            CrashReportSubmissionMode.EarlierFormat => $"Not sent: an earlier version of {Product.ShortName} wrote this report.",
            CrashReportSubmissionMode.PoliciesUnreadable => $"Not sent: the policies of {Product.ShortName} cannot be read.",
            CrashReportSubmissionMode.Forbidden => "Not sent: a policy turns telemetry off.",
            CrashReportSubmissionMode.Automatic => SendingStatus,
            CrashReportSubmissionMode.OnRequest => "Not sent: telemetry is off. Send sends this error alone.",
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "No text for the mode."),
        };
    }

    /// <summary>
    /// Returns the telemetry status that the footnote shows after a send completed.
    /// </summary>
    internal static string DescribeDelivery(TelemetryDelivery delivery)
    {
        return delivery switch
        {
            TelemetryDelivery.Sent => "Sent with the telemetry.",
            TelemetryDelivery.Kept => $"Not sent yet: {Product.ShortName} sends it at its next start.",
            TelemetryDelivery.NotSent => "Sending failed.",
            _ => throw new ArgumentOutOfRangeException(nameof(delivery), delivery, "No text for the delivery."),
        };
    }

    /// <summary>
    /// Creates the footnote: the telemetry status of the crash, then the result of Copy details or, before the
    /// user copied anything, the note that the report holds no name of the user or of the computer.
    /// </summary>
    internal static string CreateFootnote(string status, string? copied)
    {
        return status + Environment.NewLine + (copied ?? "The report holds no name of the user or of the computer.");
    }

    internal static string CreateDetails(CrashReport report, string reportName)
    {
        var text = report.Exception.Text;
        var lines = text.Take(MaxDetailLines).Select(ShortenLine).ToList();
        if (text.Count > MaxDetailLines)
        {
            lines.Add($"{text.Count - MaxDetailLines} more lines: Copy details has them all.");
        }

        if (lines.Count > 0)
        {
            lines.Add(string.Empty);
        }

        lines.Add($"Log file: {report.LogFile ?? "none"}");
        lines.Add($"Report: {reportName}");
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// Creates the text that Copy details puts on the clipboard: the product name with the version, the time, the
    /// trace ID and the names of the log file and of the report, then the full exception text.
    /// </summary>
    internal static string CreateCopiedText(CrashReport report, string reportName)
    {
        string[] lines =
        [
            $"{Product.Name} {report.Version}",
            FormatTime(report),
            $"Trace ID: {report.Trace ?? "none"}",
            $"Log file: {report.LogFile ?? "none"}",
            $"Report: {reportName}",
            string.Empty,
            .. report.Exception.Text,
        ];
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// Creates the URL of the GitHub bug report form, the form that the web UI also opens, with the version and
    /// the trace ID filled in.
    /// </summary>
    /// <remarks>
    /// The exception message and the stack trace are deliberately left out of the URL: the user pastes them or
    /// attaches the crash report.
    /// </remarks>
    internal static Uri CreateIssueAddress(CrashReport report)
    {
        var address = $"{IssueFormAddress}&application-version={Uri.EscapeDataString(report.Version)}";
        if (report.Trace is not null)
        {
            address += $"&logs={Uri.EscapeDataString($"Trace ID: {report.Trace}")}";
        }

        return new Uri(address);
    }

    private static string FormatTime(CrashReport report)
    {
        return string.Create(CultureInfo.InvariantCulture, $"Time: {report.Time.UtcDateTime:yyyy-MM-dd HH:mm:ss} UTC");
    }

    /// <summary>
    /// Returns the first <see cref="MaxMessageLines"/> lines of the message, with an ellipsis if the message has
    /// more lines.
    /// </summary>
    private static string Shorten(string message)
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

        // Do not cut between the two chars of a surrogate pair.
        var length = char.IsHighSurrogate(line[MaxLineLength - 1]) ? MaxLineLength - 1 : MaxLineLength;
        return line[..length] + Ellipsis;
    }

    /// <summary>
    /// Shows a page with the icon and the heading that are the same for a crash report and for a crash report that
    /// cannot be read.
    /// </summary>
    private static void ShowPage(TaskDialogPage page)
    {
        using var icon = CreateIcon();
        page.Caption = Product.Name;
        page.Heading = $"{Product.ShortName} encountered an error and closed unexpectedly";
        page.Icon = icon;
        page.AllowCancel = true;
        // SizeToContent makes the dialog wide enough for a whole path, which Windows would otherwise shorten.
        page.SizeToContent = true;
        _ = TaskDialog.ShowDialog(page);
    }

    /// <summary>
    /// Creates the application icon with an error overlay.
    /// </summary>
    private static TaskDialogIcon CreateIcon()
    {
        // The Windows guidelines for error messages allow this icon in place of the standard error icon when the
        // problem is for a feature that has an icon of its own
        // (https://learn.microsoft.com/windows/win32/uxguide/mess-error). The same guidelines put the technical details
        // behind a Show details button, as the expander of the dialog does.

        var size = SystemInformation.IconSize;
        var overlaySize = new Size(size.Width / 2, size.Height / 2);
        using var product = ProductIcon.Load();
        using var overlay = SystemIcons.GetStockIcon(StockIconId.Error, overlaySize.Width);
        using var bitmap = new Bitmap(size.Width, size.Height);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.DrawIcon(product, new Rectangle(Point.Empty, size));
            graphics.DrawIcon(overlay, new Rectangle(new Point(overlaySize), overlaySize));
        }

        return new TaskDialogIcon(bitmap);
    }

    /// <summary>
    /// Opens File Explorer with the crash report selected.
    /// </summary>
    private static void ShowInFolder(string reportPath)
    {
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        Process.Start(explorer, $"/select,\"{reportPath}\"")?.Dispose();
    }

    /// <summary>
    /// Runs an action that can fail for a reason outside the application: another program holds the clipboard, or
    /// the browser or File Explorer does not start.
    /// </summary>
    /// <remarks>
    /// The dialog stays open, so the user can try again.
    /// </remarks>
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

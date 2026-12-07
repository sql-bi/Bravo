using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Core.Hosting;
using Bravo.Desktop.Diagnostics;
using Xunit;

namespace Bravo.Desktop.Tests.Diagnostics;

public sealed class UnhandledExceptionDialogTests
{
    private const string TraceId = "4bf92f3577b34da6a3ce929d0e0e4736";

    private const string LogFileName = "Bravo-20261122-093015-42.log";

    private static readonly DateTimeOffset s_time = new(2026, 11, 22, 10, 42, 7, TimeSpan.FromHours(1));

    private static readonly string s_summary = UnhandledExceptionDialog.CreateSummary("1.1.0", s_time, TraceId, LogFileName);

    // The handler shows the dialog on the thread whose exception is unhandled, which can be any thread. The test
    // closes the dialog as soon as it's created, and fails rather than wait for a dialog that stays open.
    [Fact]
    public async Task Show_OnThreadPoolThread_ShowsPageWithoutPersonalDataUntilClosed()
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var exception = new InvalidOperationException($@"Can't open {userProfile}\model.pbix.");
        TaskDialogPage? shown = null;

        // Main enables the visual styles, which a task dialog requires.
        Application.EnableVisualStyles();

        await Task.Run(
            () => UnhandledExceptionDialog.Show(exception, s_time, TraceId, LogFileName, page =>
            {
                shown = page;
                page.Created += (_, _) => page.BoundDialog!.Close();
            }),
            TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.NotNull(shown);
        Assert.Equal($"{BravoHostEnvironment.ProductName} ran into a problem and needs to close", shown.Heading);
        Assert.Contains("model.pbix. (InvalidOperationException)", shown.Text, StringComparison.Ordinal);
        Assert.Contains($"Trace ID: {TraceId}", shown.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(userProfile, shown.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(["&Copy details", "&Report on GitHub", "Close"], shown.Buttons.Select(button => button.ToString()));
    }

    // Users send a screenshot of the dialog, which must be enough to find the run in the log.
    [Fact]
    public void CreateText_Exception_ShowsErrorThenSummary()
    {
        var lines = Lines(UnhandledExceptionDialog.CreateText("InvalidOperationException", "It failed.", s_summary));

        Assert.Equal(["It failed. (InvalidOperationException)", "", .. Lines(s_summary)], lines);
    }

    [Fact]
    public void CreateText_EmptyMessage_ShowsOnlyType()
    {
        var lines = Lines(UnhandledExceptionDialog.CreateText("IOException", "", s_summary));

        Assert.Equal("IOException", lines[0]);
    }

    // An exception message can contain a whole query, which would make the dialog taller than the screen.
    [Fact]
    public void CreateText_LongMessage_ShowsFirstLinesWithEllipsis()
    {
        var lines = Lines(UnhandledExceptionDialog.CreateText("InvalidOperationException", "One\nTwo\nThree\nFour", s_summary));

        Assert.Equal(["One", "Two", "Three… (InvalidOperationException)", ""], lines[..4]);
    }

    [Fact]
    public void CreateText_LineLongerThanLimit_IsTruncatedWithEllipsis()
    {
        var message = new string('x', UnhandledExceptionDialog.MaxLineLength + 10);

        var lines = Lines(UnhandledExceptionDialog.CreateText("InvalidOperationException", message, s_summary));

        Assert.Equal($"{message[..UnhandledExceptionDialog.MaxLineLength]}… (InvalidOperationException)", lines[0]);
    }

    // A crash before the host is built has no log file.
    [Theory]
    [InlineData(LogFileName, LogFileName)]
    [InlineData(null, "none")]
    public void CreateSummary_Crash_HasVersionUtcTimeTraceIdAndLogFile(string? logFileName, string expectedLogFile)
    {
        var lines = Lines(UnhandledExceptionDialog.CreateSummary("1.1.0", s_time, TraceId, logFileName));

        string[] expected =
        [
            "Version: 1.1.0",
            "Time: 2026-11-22 09:42:07 UTC",
            $"Trace ID: {TraceId}",
            $"Log file: {expectedLogFile}",
        ];
        Assert.Equal(expected, lines);
    }

    // The copied text has the facts that the dialog shows, under the same labels, followed by the full text of
    // the exception.
    [Fact]
    public void CreateCopiedText_Exception_StartsWithProductAndSummary()
    {
        var exceptionText = "System.InvalidOperationException: It failed." + Environment.NewLine + "   at Bravo.Desktop.Program.Main()";

        var lines = Lines(UnhandledExceptionDialog.CreateCopiedText(s_summary, exceptionText));

        string[] expected =
        [
            BravoHostEnvironment.ProductName,
            .. Lines(s_summary),
            "",
            "System.InvalidOperationException: It failed.",
            "   at Bravo.Desktop.Program.Main()",
        ];
        Assert.Equal(expected, lines);
    }

    // The address selects the issue form and its labels. The field IDs are those of
    // .github/ISSUE_TEMPLATE/bug_report.yml. The address becomes public when the issue is created, so it has
    // nothing from the exception.
    [Fact]
    public void CreateIssueAddress_VersionAndTraceId_OpensBugReportFormWithBoth()
    {
        var address = UnhandledExceptionDialog.CreateIssueAddress("1.1.0-preview.3+5ebf9429", TraceId);

        var expected = "https://github.com/sql-bi/Bravo/issues/new?labels=bug%2Cuntriaged&template=bug_report.yml"
            + "&application-version=1.1.0-preview.3%2B5ebf9429&logs=Trace%20ID%3A%204bf92f3577b34da6a3ce929d0e0e4736";
        Assert.Equal(expected, address.AbsoluteUri);
    }

    private static string[] Lines(string text)
    {
        return text.Split(Environment.NewLine);
    }
}

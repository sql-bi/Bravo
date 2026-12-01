using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Desktop.Diagnostics;
using Bravo.Desktop.Telemetry;
using Xunit;

namespace Bravo.Desktop.Tests.Diagnostics;

public sealed class CrashReportDialogTests
{
    private const string ReportName = "Bravo-20261122-093015-42.crash.json";

    // A screenshot of the dialog is enough for support to find the run in the log.
    [Fact]
    public void CreateText_Report_ShowsTheErrorTheVersionTheTimeInUtcAndTheTrace()
    {
        var lines = Lines(CrashReportDialog.CreateText(CreateReport()));

        string[] expected =
        [
            "It failed. (InvalidOperationException)",
            "",
            "Version: 1.1.0",
            "Time: 2026-11-22 09:42:07 UTC",
            "Trace ID: 4bf92f3577b34da6a3ce929d0e0e4736",
        ];
        Assert.Equal(expected, lines);
    }

    // An exception message can contain a whole query, which would make the dialog taller than the screen.
    [Fact]
    public void CreateText_LongMessage_ShowsItsFirstLinesWithAnEllipsis()
    {
        var report = CreateReport();
        report = report with { Exception = report.Exception with { Message = "One\nTwo\nThree\nFour" } };

        var lines = Lines(CrashReportDialog.CreateText(report));

        Assert.Equal(["One", "Two", "Three… (InvalidOperationException)", ""], lines[..4]);
    }

    [Fact]
    public void CreateText_LineLongerThanTheLimit_IsCutWithAnEllipsis()
    {
        var report = CreateReport();
        var message = new string('x', CrashReportDialog.MaxLineLength + 10);
        report = report with { Exception = report.Exception with { Message = message } };

        var lines = Lines(CrashReportDialog.CreateText(report));

        Assert.Equal($"{message[..CrashReportDialog.MaxLineLength]}… (InvalidOperationException)", lines[0]);
    }

    // The full name of a generic type ends with its type arguments, each with its assembly name and version.
    [Fact]
    public void CreateText_GenericExceptionType_ShowsTheNameOfTheType()
    {
        var report = CreateReport();
        var type = "Bravo.Failures.ModelException`1[[System.String, System.Private.CoreLib, Version=10.0.0.0, "
            + "Culture=neutral, PublicKeyToken=7cec85d7bea7798e]]";
        report = report with { Exception = report.Exception with { Type = type } };

        var lines = Lines(CrashReportDialog.CreateText(report));

        Assert.Equal("It failed. (ModelException`1)", lines[0]);
    }

    [Fact]
    public void CreateText_ReportWithoutATrace_SaysSo()
    {
        var report = CreateReport() with { Trace = null };

        Assert.EndsWith("Trace ID: none", CrashReportDialog.CreateText(report), StringComparison.Ordinal);
    }

    [Fact]
    public void CreateDetails_Report_ShowsTheTextOfTheExceptionTheLogAndTheReport()
    {
        var report = CreateReport();

        var lines = Lines(CrashReportDialog.CreateDetails(report, ReportName));

        string[] expected =
        [
            .. report.Exception.Text,
            "",
            "Log file: Bravo-20261122-093015-42.log",
            $"Report: {ReportName}",
        ];
        Assert.Equal(expected, lines);
    }

    // A task dialog does not scroll: a long stack trace would make it taller than the screen.
    [Fact]
    public void CreateDetails_LongText_ShowsTheFirstLinesAndHowManyAreLeftOut()
    {
        var text = Enumerable.Range(1, CrashReportDialog.MaxDetailLines + 5)
            .Select(line => $"   at Line{line}")
            .ToList();
        var report = CreateReport();
        report = report with { Exception = report.Exception with { Text = text } };

        var lines = Lines(CrashReportDialog.CreateDetails(report, ReportName));

        Assert.Equal(text.Take(CrashReportDialog.MaxDetailLines), lines.Take(CrashReportDialog.MaxDetailLines));
        Assert.Equal("5 more lines: Copy details has them all.", lines[CrashReportDialog.MaxDetailLines]);
    }

    [Fact]
    public void CreateDetails_ReportWithoutText_StartsWithTheLog()
    {
        var report = CreateReport();
        report = report with { Exception = report.Exception with { Text = [] } };

        var lines = Lines(CrashReportDialog.CreateDetails(report, ReportName));

        Assert.Equal(["Log file: Bravo-20261122-093015-42.log", $"Report: {ReportName}"], lines);
    }

    // The copied text starts with the same facts as the dialog, under the same labels, followed by the full text of
    // the exception.
    [Fact]
    public void CreateCopiedText_Report_StartsWithTheBuildTheTimeTheTraceAndTheFiles()
    {
        var report = CreateReport();

        var lines = Lines(CrashReportDialog.CreateCopiedText(report, ReportName));

        string[] expected =
        [
            $"{Product.Name} 1.1.0",
            "Time: 2026-11-22 09:42:07 UTC",
            "Trace ID: 4bf92f3577b34da6a3ce929d0e0e4736",
            "Log file: Bravo-20261122-093015-42.log",
            $"Report: {ReportName}",
            "",
            .. report.Exception.Text,
        ];
        Assert.Equal(expected, lines);
    }

    // The URL selects the issue form and the labels; the field IDs are those of
    // .github/ISSUE_TEMPLATE/bug_report.yml.
    [Fact]
    public void CreateIssueAddress_Report_OpensTheBugReportFormWithTheVersionAndTheTrace()
    {
        var address = CrashReportDialog.CreateIssueAddress(CreateReport());

        var expected = "https://github.com/sql-bi/Bravo/issues/new?labels=bug%2Cuntriaged&template=bug_report.yml"
            + "&application-version=1.1.0&logs=Trace%20ID%3A%204bf92f3577b34da6a3ce929d0e0e4736";
        Assert.Equal(expected, address.AbsoluteUri);
    }

    [Fact]
    public void CreateIssueAddress_ReportWithoutTrace_FillsOnlyTheVersion()
    {
        var report = CreateReport() with { Trace = null, Version = "1.1.0-preview.3+5ebf9429" };

        var address = CrashReportDialog.CreateIssueAddress(report);

        var expected = "&template=bug_report.yml&application-version=1.1.0-preview.3%2B5ebf9429";
        Assert.EndsWith(expected, address.AbsoluteUri, StringComparison.Ordinal);
    }

    // The URL becomes public when the issue is created, so it contains nothing from the exception.
    [Fact]
    public void CreateIssueAddress_Report_LeavesOutTheMessageAndTheText()
    {
        var report = CreateReport();

        var address = Uri.UnescapeDataString(CrashReportDialog.CreateIssueAddress(report).AbsoluteUri);

        Assert.DoesNotContain(report.Exception.Message, address, StringComparison.Ordinal);
        Assert.DoesNotContain(report.Exception.Type, address, StringComparison.Ordinal);
    }

    [Fact]
    public void CreateFootnote_BeforeCopy_SaysWhatBecameOfTheTelemetryThenWhatTheReportLeavesOut()
    {
        var footnote = CrashReportDialog.CreateFootnote(CrashReportDialog.DescribeDelivery(TelemetryDelivery.Sent), copied: null);

        Assert.Equal(["Sent with the telemetry.", "The report holds no name of the user or of the computer."], Lines(footnote));
    }

    [Fact]
    public void CreateFootnote_AfterCopy_SaysWhetherItWorked()
    {
        var footnote = CrashReportDialog.CreateFootnote("Sending failed.", "The details are in the clipboard.");

        Assert.Equal(["Sending failed.", "The details are in the clipboard."], Lines(footnote));
    }

    // The dialog tells the user whether the crash was sent from the computer.
    [Theory]
    [InlineData(CrashReportSubmissionMode.NoTelemetry, "Not sent: this build has no telemetry.")]
    [InlineData(CrashReportSubmissionMode.EarlierFormat, "Not sent: an earlier version of Bravo wrote this report.")]
    [InlineData(CrashReportSubmissionMode.PoliciesUnreadable, "Not sent: the policies of Bravo cannot be read.")]
    [InlineData(CrashReportSubmissionMode.Forbidden, "Not sent: a policy turns telemetry off.")]
    [InlineData(CrashReportSubmissionMode.Automatic, "Sending with the telemetry…")]
    [InlineData(CrashReportSubmissionMode.OnRequest, "Not sent: telemetry is off. Send sends this error alone.")]
    public void DescribeMode_EveryMode_SaysWhetherTheCrashIsSent(int mode, string expected)
    {
        Assert.Equal(expected, CrashReportDialog.DescribeMode((CrashReportSubmissionMode)mode));
    }

    [Theory]
    [InlineData(TelemetryDelivery.Sent, "Sent with the telemetry.")]
    [InlineData(TelemetryDelivery.Kept, "Not sent yet: Bravo sends it at its next start.")]
    [InlineData(TelemetryDelivery.NotSent, "Sending failed.")]
    public void DescribeDelivery_EveryDelivery_SaysWhatBecameOfTheCrash(int delivery, string expected)
    {
        Assert.Equal(expected, CrashReportDialog.DescribeDelivery((TelemetryDelivery)delivery));
    }

    // A second send would also send the item that the first send left in the telemetry store, so Send stays
    // disabled. The user can still copy the details or report the crash.
    [Fact]
    public async Task SendAsync_SendThatFailed_LeavesSendOffAndSaysSo()
    {
        var send = new TaskDialogButton("&Send");
        var statuses = new List<string>();

        await CrashReportDialog.SendAsync(send, () => Task.FromResult(TelemetryDelivery.NotSent), statuses.Add);

        Assert.False(send.Enabled);
        Assert.Equal(["Sending with the telemetry…", "Sending failed."], statuses);
    }

    // Bravo writes the time in UTC. A report edited by hand can have a UTC offset, which the dialog converts to UTC.
    private static CrashReport CreateReport()
    {
        return new CrashReport
        {
            Version = "1.1.0",
            Time = new DateTimeOffset(2026, 11, 22, 10, 42, 7, TimeSpan.FromHours(1)),
            Trace = "4bf92f3577b34da6a3ce929d0e0e4736",
            LogFile = "Bravo-20261122-093015-42.log",
            Exception = new CrashReportError
            {
                Type = "System.InvalidOperationException",
                Message = "It failed.",
                Text =
                [
                    "System.InvalidOperationException: It failed.",
                    "   at Bravo.Desktop.Program.Main(String[] args)",
                ],
            },
        };
    }

    private static string[] Lines(string text)
    {
        return text.ReplaceLineEndings("\n").Split('\n');
    }
}

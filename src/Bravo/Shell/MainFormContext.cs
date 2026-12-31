using System;
using System.Threading;
using System.Windows.Forms;
using Bravo.Core.Startup;
using Bravo.Platform.Windows.PowerBI.Desktop;
using Bravo.Platform.Windows.SingleInstance;
using Microsoft.Extensions.Logging;

namespace Bravo.Shell;

/// <summary>
/// Runs Bravo until its window closes. If the user starts Bravo again in the meantime, brings the window to the
/// foreground and queues the new arguments for the page.
/// </summary>
internal sealed class MainFormContext : ApplicationContext
{
    private readonly CancellationTokenSource _closing = new();
    private readonly ApplicationInstance _instance;
    private readonly ILogger<MainFormContext> _logger;
    private readonly MainForm _mainForm;
    private readonly StartupQueue _startups;

    public MainFormContext(
        MainForm mainForm,
        ApplicationInstance instance,
        StartupQueue startups,
        ILogger<MainFormContext> logger)
        : base(mainForm)
    {
        _instance = instance;
        _logger = logger;
        _mainForm = mainForm;
        _startups = startups;

        _mainForm.Load += OnMainFormLoad;
    }

    protected override void Dispose(bool disposing)
    {
        // Do this first: it closes a window that is still open, and OnMainFormClosed uses _closing.
        base.Dispose(disposing);

        if (disposing)
        {
            _closing.Dispose();
        }
    }

    protected override void OnMainFormClosed(object? sender, EventArgs e)
    {
        _closing.Cancel();

        base.OnMainFormClosed(sender, e);
    }

    private async void OnMainFormLoad(object? sender, EventArgs e)
    {
        await _instance.ListenAsync(OnRedirected, _logger, _closing.Token);
    }

    private void OnRedirected(string[] args, int processId)
    {
        var reportName = DesktopExternalTool.GetReportName(processId);
        _startups.Enqueue(new StartupRequest(CommandLineArguments.Parse(args), reportName));
        ForegroundWindow.Set(_mainForm.Handle);
    }
}

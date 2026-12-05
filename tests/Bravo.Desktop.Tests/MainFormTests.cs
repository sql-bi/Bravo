using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Core.Hosting;
using Bravo.Desktop.Tests.Hosting;
using Xunit;

namespace Bravo.Desktop.Tests;

public sealed class MainFormTests
{
    [Fact]
    public void GetTitle_ReleaseBuild_IsTheProductNameAndTheVersion()
    {
        var environment = CreateEnvironment("Production", "1.1.0-beta.1");

        Assert.Equal("Bravo for Power BI - v1.1.0-beta.1", MainForm.GetTitle(environment, hideVersion: false));
    }

    [Fact]
    public void GetTitle_ReleaseBuildWithTheVersionHidden_IsTheProductName()
    {
        var environment = CreateEnvironment("Production", "1.1.0");

        Assert.Equal("Bravo for Power BI", MainForm.GetTitle(environment, hideVersion: true));
    }

    [Fact]
    public void GetTitle_DevelopmentBuild_SaysSo()
    {
        var environment = CreateEnvironment("Development", "1.1.0");

        Assert.Equal("Bravo for Power BI - v1.1.0 [development build]", MainForm.GetTitle(environment, hideVersion: false));
    }

    [Fact]
    public void GetTitle_DevelopmentBuildWithTheVersionHidden_StillSaysSo()
    {
        var environment = CreateEnvironment("Development", "1.1.0");

        Assert.Equal("Bravo for Power BI [development build]", MainForm.GetTitle(environment, hideVersion: true));
    }

    // Closing the form disposes the WebView2 control. If the control is still initializing, the initialization
    // fails with E_ABORT.
    [Fact]
    public void RunMessageLoop_ClosedWhileWebView2Initializes_EndsWithoutAnException()
    {
        using var appData = new TemporaryDirectory();

        // The form adds the WebView2 control just before it starts the initialization.
        RunMessageLoop(appData, form => form.ControlAdded += (_, _) => form.BeginInvoke(form.Close));
    }

    // A service calls InvokeAsync from the thread of an API request, for example to show a dialog that the form
    // owns.
    [Fact]
    public async Task InvokeAsync_FromAnotherThreadWhileTheFormIsShown_InvokesTheCallbackOnTheUIThreadWithTheWindowHandle()
    {
        using var appData = new TemporaryDirectory();
        string? expected = null;
        Task<string?>? invoking = null;

        RunMessageLoop(appData, form => form.Shown += (_, _) =>
        {
            expected = $"{form.Handle} on thread {Environment.CurrentManagedThreadId}";
            invoking = Task.Run(async () =>
            {
                var result = await form.InvokeAsync(
                    handle => $"{handle} on thread {Environment.CurrentManagedThreadId}",
                    CancellationToken.None);
                form.RequestClose();

                return result;
            });
        });

        Assert.NotNull(invoking);
        Assert.Equal(expected, await invoking);
    }

    [Fact]
    public async Task InvokeAsync_FormNotShown_ReturnsNullWithoutInvokingTheCallback()
    {
        using var appData = new TemporaryDirectory();
        var isInvoked = false;
        Task<string?>? invoking = null;
        var thread = new Thread(() =>
        {
            using var form = new MainForm(TestHost.CreateEnvironment(appData));
            invoking = form.InvokeAsync(
                _ =>
                {
                    isInvoked = true;
                    return "invoked";
                },
                CancellationToken.None);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.NotNull(invoking);
        Assert.Null(await invoking);
        Assert.False(isInvoked);
    }

    // Windows Forms discards a callback that is still queued when the form closes, and it never completes the
    // task of that invocation.
    [Fact]
    public async Task InvokeAsync_FormClosesBeforeTheCallbackRuns_ReturnsNullWithoutInvokingTheCallback()
    {
        using var appData = new TemporaryDirectory();
        var isInvoked = false;
        Task<string?>? invoking = null;

        RunMessageLoop(appData, form => form.Shown += (_, _) =>
        {
            // The message loop can't run the callback before this handler returns, and by then the form has
            // closed.
            invoking = form.InvokeAsync(
                _ =>
                {
                    isInvoked = true;
                    return "invoked";
                },
                CancellationToken.None);
            form.Close();
        });

        Assert.NotNull(invoking);
        Assert.Null(await invoking.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.False(isInvoked);
    }

    // Runs the message loop of a new main form on an STA thread, and returns after the loop ends. The test
    // fails if the loop throws or doesn't end.
    private static void RunMessageLoop(TemporaryDirectory appData, Action<MainForm> configure)
    {
        MainForm? mainForm = null;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            // Without a handler, Windows Forms reports an exception from the message loop in a dialog box.
            Application.ThreadException += (_, e) =>
            {
                failure = e.Exception;
                Application.ExitThread();
            };

            using var form = new MainForm(TestHost.CreateEnvironment(appData));
            mainForm = form;
            configure(form);
            form.RunMessageLoop();
        })
        {
            IsBackground = true,
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        var ended = thread.Join(TimeSpan.FromSeconds(30));
        if (!ended)
        {
            mainForm?.RequestClose();
        }

        Assert.True(ended, "The message loop did not end.");
        Assert.Null(failure);
    }

    private static BravoHostEnvironment CreateEnvironment(string environmentName, string version)
    {
        return new BravoHostEnvironment
        {
            EnvironmentName = environmentName,
            ApplicationVersion = version,
            ContentRootPath = @"C:\Program Files\Bravo",
            AppDataDirectory = @"C:\Tests\data",
        };
    }
}

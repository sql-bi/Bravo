using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Core.Browser;
using Bravo.Core.Hosting;
using Bravo.Core.Settings;
using Bravo.Desktop.Tests.Hosting;
using Bravo.Desktop.Tests.WebView;
using Bravo.Desktop.WebView;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Windows.Win32;
using Xunit;

namespace Bravo.Desktop.Tests;

/// <summary>
/// The tests that show the form build the application as <c>Program.Main</c> does, with a test page in place of
/// the web UI and the WebView2 user data folder in a temporary directory.
/// </summary>
public sealed class MainFormTests
{
    [Fact]
    public void GetTitle_ReleaseBuild_IsTheProductNameAndTheVersion()
    {
        var environment = CreateEnvironment("Production", "1.1.0-beta.1");

        Assert.Equal("Bravo for Power BI - v1.1.0-beta.1", MainForm.GetTitle(environment, showVersion: true));
    }

    [Fact]
    public void GetTitle_ReleaseBuildWithTheVersionHidden_IsTheProductName()
    {
        var environment = CreateEnvironment("Production", "1.1.0");

        Assert.Equal("Bravo for Power BI", MainForm.GetTitle(environment, showVersion: false));
    }

    [Fact]
    public void GetTitle_DevelopmentBuild_SaysSo()
    {
        var environment = CreateEnvironment("Development", "1.1.0");

        Assert.Equal("Bravo for Power BI - v1.1.0 [development build]", MainForm.GetTitle(environment, showVersion: true));
    }

    [Fact]
    public void GetTitle_DevelopmentBuildWithTheVersionHidden_StillSaysSo()
    {
        var environment = CreateEnvironment("Development", "1.1.0");

        Assert.Equal("Bravo for Power BI [development build]", MainForm.GetTitle(environment, showVersion: false));
    }

    // The failure is passed by name. WebViewFailure isn't public, and a public test method can't have a
    // parameter whose type isn't public. The exit codes are the numbers, because scripts and installers read
    // them. Every released version exits with 1223 when the WebView2 Runtime isn't installed.
    [Theory]
    [InlineData(nameof(WebViewFailure.HostPageNotFound), 2)]
    [InlineData(nameof(WebViewFailure.RuntimeNotFound), 1223)]
    [InlineData(nameof(WebViewFailure.InitializationFailed), 3)]
    [InlineData(nameof(WebViewFailure.RenderProcessExited), 4)]
    [InlineData(nameof(WebViewFailure.BrowserProcessExited), 4)]
    public void GetExitCode_WebViewFailure_IsTheExitCodeOfThatFailure(string failure, int exitCode)
    {
        Assert.Equal(exitCode, MainForm.GetExitCode(Enum.Parse<WebViewFailure>(failure)));
    }

    // The download link for the Evergreen WebView2 Runtime installer.
    [Fact]
    public void CreateFailurePage_RuntimeNotFound_LinksToTheRuntimeDownload()
    {
        var page = MainForm.CreateFailurePage(WebViewFailure.RuntimeNotFound, exception: null);

        Assert.True(page.EnableLinks);
        Assert.Contains(
            "<a href=\"https://go.microsoft.com/fwlink/p/?LinkId=2124703\">", page.Text, StringComparison.Ordinal);
    }

    // The form opens the link with the browser launcher, which opens only a URL on a trusted site.
    [Fact]
    public void CreateFailurePage_RuntimeNotFound_LinksToATrustedSite()
    {
        Assert.True(TrustedSites.Contains(new Uri(MainForm.RuntimeDownloadUrl)));
    }

    [Theory]
    [InlineData(nameof(WebViewFailure.HostPageNotFound))]
    [InlineData(nameof(WebViewFailure.InitializationFailed))]
    [InlineData(nameof(WebViewFailure.RenderProcessExited))]
    [InlineData(nameof(WebViewFailure.BrowserProcessExited))]
    public void CreateFailurePage_AnyOtherFailure_HasAHeadingAndATextAndNoLink(string failure)
    {
        var page = MainForm.CreateFailurePage(Enum.Parse<WebViewFailure>(failure), exception: null);

        Assert.Equal("Bravo for Power BI", page.Caption);
        Assert.NotEmpty(page.Heading!);
        Assert.NotEmpty(page.Text!);
        Assert.False(page.EnableLinks);
        Assert.DoesNotContain("<a ", page.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void CreateFailurePage_InitializationFailed_IncludesTheExceptionTypeAndMessage()
    {
        var exception = new UnauthorizedAccessException("Access is denied.");

        var page = MainForm.CreateFailurePage(WebViewFailure.InitializationFailed, exception);

        Assert.Contains("System.UnauthorizedAccessException: Access is denied.", page.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void CreateFailurePage_ValueThatIsNotAFailure_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => MainForm.CreateFailurePage((WebViewFailure)99, exception: null));
    }

    // Windows can't open the link if, for example, no program is associated with the https URL scheme.
    [Fact]
    public void OpenLink_WindowsCannotOpenTheUrl_DoesNotThrow()
    {
        var browserLauncher = Substitute.For<IBrowserLauncher>();
        browserLauncher.When(launcher => launcher.Open(new Uri(MainForm.RuntimeDownloadUrl))).Throw(new Win32Exception(1155));

        MainForm.OpenLink(browserLauncher, MainForm.RuntimeDownloadUrl);

        browserLauncher.Received(1).Open(new Uri(MainForm.RuntimeDownloadUrl));
    }

    [Theory]
    [InlineData(Theme.Light, false, false)]
    [InlineData(Theme.Light, true, false)]
    [InlineData(Theme.Dark, false, true)]
    [InlineData(Theme.Dark, true, true)]
    [InlineData(Theme.Auto, false, false)]
    [InlineData(Theme.Auto, true, true)]
    public void IsDarkMode_AnyTheme_OnlyAutoFollowsTheSystemMode(Theme theme, bool isSystemDarkMode, bool expected)
    {
        Assert.Equal(expected, MainForm.IsDarkMode(theme, isSystemDarkMode));
    }

    [Fact]
    public void IsDarkMode_ValueThatIsNotATheme_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => MainForm.IsDarkMode((Theme)99, isSystemDarkMode: false));
    }

    // The form shows its background color until the web UI is rendered, so a different color would flash.
    [Theory]
    [InlineData(false, "window-back-color")]
    [InlineData(true, "window-back-color-dark")]
    public void GetBackColor_AnyColorScheme_IsTheWebUIBackgroundColor(bool isDarkMode, string variableName)
    {
        var colors = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "web", "css", "colors.less"));
        var match = Regex.Match(colors, $@"^\s*@{variableName}:\s*(#[0-9A-Fa-f]{{6}})\s*;", RegexOptions.Multiline);

        Assert.True(match.Success, $"web/css/colors.less doesn't define @{variableName}.");
        Assert.Equal(match.Groups[1].Value.ToUpperInvariant(), ColorTranslator.ToHtml(MainForm.GetBackColor(isDarkMode)));
    }

    [Fact]
    public void IsDarkModeValue_Zero_ReturnsTrue()
    {
        Assert.True(MainForm.IsDarkModeValue(0));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    [InlineData(2)]
    public void IsDarkModeValue_AnyOtherNumber_ReturnsFalse(int value)
    {
        Assert.False(MainForm.IsDarkModeValue(value));
    }

    // A version of Windows without the app mode has no registry value, and the value can have another registry
    // type.
    [Fact]
    public void IsDarkModeValue_NoValueOrAnotherType_ReturnsFalse()
    {
        Assert.False(MainForm.IsDarkModeValue(null));
        Assert.False(MainForm.IsDarkModeValue("0"));
        Assert.False(MainForm.IsDarkModeValue(0L));
    }

    // Windows Forms reads the app mode from the same registry value, on Windows 11 only. Where it does, the two
    // results agree.
    [Fact]
    public void IsSystemDarkMode_OnWindows11_AgreesWithWindowsForms()
    {
        Assert.SkipUnless(OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000), "Windows Forms reads the app mode on Windows 11 only.");
        Assert.SkipWhen(SystemInformation.HighContrast, "Windows Forms reports the light mode with a contrast theme.");

        Assert.Equal(Application.SystemColorMode == SystemColorMode.Dark, MainForm.IsSystemDarkMode());
    }

    // The test doesn't see what Windows draws. Check the title bar by hand.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TrySetTitleBarDarkMode_WindowOnThisVersionOfWindows_ReturnsTrue(bool isDarkMode)
    {
        using var window = new RecordingForm();

        Assert.True(MainForm.TrySetTitleBarDarkMode(window.Handle, isDarkMode));
    }

    // The title bar ends up drawn for the window's real activation state, because that's the last WM_NCACTIVATE
    // message that the window receives.
    [Theory]
    [InlineData(true, new[] { false, true })]
    [InlineData(false, new[] { true, false })]
    public void RedrawTitleBar_AnyWindow_SendsTheOppositeActivationAndThenTheRealOne(bool isActive, bool[] expected)
    {
        using var window = new RecordingForm();
        _ = window.Handle;
        window.Activations.Clear();

        MainForm.RedrawTitleBar(window.Handle, isActive);

        Assert.Equal(expected, window.Activations);
    }

    // Closing the form disposes the WebView2 control. If the control is still initializing, the initialization
    // fails with E_ABORT, which must not end the application as a WebView2 failure.
    [Fact]
    public void RunMessageLoop_ClosedWhileWebView2Initializes_ReturnsSuccess()
    {
        // The manager adds the WebView2 control to the form just before it starts the initialization.
        var exitCode = RunMessageLoop(form => form.ControlAdded += (_, _) => form.BeginInvoke(form.Close));

        Assert.Equal(ExitCode.Success, exitCode);
    }

    // The web UI saves the user settings through the API, on the request thread, and the form follows
    // the theme.
    [Fact]
    public async Task SettingsChanged_ThemeChanges_AppliesTheThemeOnTheUIThread()
    {
        Task<(bool WasDark, Color After)>? changing = null;

        RunMessageLoop((form, services) => form.Shown += (_, _) =>
        {
            var isDark = form.BackColor == MainForm.GetBackColor(isDarkMode: true);
            changing = Task.Run(async () =>
            {
                var settings = services.GetRequiredService<IUserSettingsStore>();
                var theme = isDark ? Theme.Light : Theme.Dark;
                await settings.SaveAsync(settings.Current with { Theme = theme }, CancellationToken.None);

                // The form applies the theme in a callback that it posts to the UI thread, so a callback that
                // is posted afterward sees the result.
                var after = await form.InvokeAsync(_ => (object)form.BackColor, CancellationToken.None);
                form.RequestClose();

                return (isDark, (Color)after!);
            });
        });

        Assert.NotNull(changing);
        var (wasDark, after) = await changing;
        Assert.Equal(MainForm.GetBackColor(isDarkMode: !wasDark), after);
    }

    // A service calls InvokeAsync from an API request thread, for example to get the window handle for a
    // dialog that the form owns.
    [Fact]
    public async Task InvokeAsync_FromAnotherThreadWhileTheFormIsShown_InvokesTheCallbackOnTheUIThreadWithTheWindowHandle()
    {
        string? expected = null;
        Task<string?>? invoking = null;

        RunMessageLoop(form => form.Shown += (_, _) =>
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
            using var app = TestHost.CreateBuilder(appData).Build();
            var form = (MainForm)app.Services.GetRequiredService<IMainForm>();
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
        var isInvoked = false;
        Task<string?>? invoking = null;

        RunMessageLoop(form => form.Shown += (_, _) =>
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

    private static int RunMessageLoop(Action<MainForm> configure)
    {
        return RunMessageLoop((form, _) => configure(form));
    }

    // Builds and starts the application on an STA thread, runs the message loop of its main form, and returns
    // the exit code after the loop ends. The test fails if the loop throws or doesn't end.
    private static int RunMessageLoop(Action<MainForm, IServiceProvider> configure)
    {
        using var appData = new TemporaryDirectory();
        using var site = new WebViewTestSite(waitForWebView2ToExit: true);
        MainForm? mainForm = null;
        Exception? failure = null;
        var exitCode = -1;
        var thread = new Thread(() =>
        {
            // Without a handler, Windows Forms reports an exception from the message loop in a dialog box.
            Application.ThreadException += (_, e) =>
            {
                failure = e.Exception;
                Application.ExitThread();
            };

            var builder = TestHost.CreateBuilder(appData);
            builder.Services.Configure<WebViewOptions>(site.Configure);
            using var app = builder.Build();

            // WebView2 gets the API address, which exists only after the host has started.
            app.StartAsync().GetAwaiter().GetResult();
            try
            {
                var form = (MainForm)app.Services.GetRequiredService<IMainForm>();
                mainForm = form;
                configure(form, app.Services);
                exitCode = form.RunMessageLoop();
            }
            finally
            {
                Task.Run(() => app.StopAsync()).GetAwaiter().GetResult();
            }
        })
        {
            IsBackground = true,
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        var ended = thread.Join(TimeSpan.FromSeconds(60));
        if (!ended)
        {
            mainForm?.RequestClose();
        }

        Assert.True(ended, "The message loop did not end.");
        Assert.Null(failure);

        return exitCode;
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

    // Records the WM_NCACTIVATE messages that the window receives. A message that is sent to a window of the
    // calling thread is delivered synchronously, so the test needs no message loop. The window is never shown.
    private sealed class RecordingForm : Form
    {
        public List<bool> Activations { get; } = [];

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == (int)TestPInvoke.WM_NCACTIVATE)
            {
                Activations.Add(m.WParam != 0);
            }

            base.WndProc(ref m);
        }
    }
}

using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Desktop.Network;
using Xunit;

namespace Bravo.Desktop.Tests.Network;

/// <summary>
/// No test shows the Windows credential dialog, which can't be automated. A function that the test passes
/// stands in for it. The other tests pack and unpack the dialog's authentication buffers in memory. No test
/// stores credentials.
/// </summary>
public sealed class ProxyCredentialPromptTests : IDisposable
{
    private readonly FakeMainForm _mainForm = new();
    private readonly MainFormDispatcher _dispatcher = new();
    private readonly FakeDialog _dialog = new();

    public void Dispose()
    {
        _dialog.Dispose();
        _mainForm.Dispose();
    }

    [Fact]
    public async Task PromptForCredentialsAsync_NoMainForm_ReturnsNullWithoutShowingTheDialog()
    {
        var prompt = new ProxyCredentialPrompt(_dispatcher, _dialog.Show);

        var credential = await prompt.PromptForCredentialsAsync(userName: null, TestContext.Current.CancellationToken);

        Assert.Null(credential);
        Assert.Equal(0, _dialog.ShowCount);
    }

    [Fact]
    public async Task PromptForCredentialsAsync_UserEntersADomainAndAUserName_ReturnsThemAsSeparateValues()
    {
        _dispatcher.Attach(_mainForm);
        (nint OwnerHandle, string? UserName)? shown = null;
        var prompt = new ProxyCredentialPrompt(_dispatcher, (ownerHandle, userName) =>
        {
            shown = (ownerHandle, userName);
            return (@"CONTOSO\test-user", "test-password");
        });

        var credential = await prompt.PromptForCredentialsAsync("stored-user", TestContext.Current.CancellationToken);

        Assert.Equal((FakeMainForm.Handle, "stored-user"), shown);
        Assert.NotNull(credential);
        Assert.Equal(("test-user", "CONTOSO", "test-password"), (credential.UserName, credential.Domain, credential.Password));
    }

    [Fact]
    public async Task PromptForCredentialsAsync_UserCancelsTheDialog_ReturnsNull()
    {
        _dispatcher.Attach(_mainForm);
        var prompt = new ProxyCredentialPrompt(_dispatcher, (_, _) => null);

        var credential = await prompt.PromptForCredentialsAsync(userName: null, TestContext.Current.CancellationToken);

        Assert.Null(credential);
    }

    // Credentials without a user name can't authenticate to any proxy server.
    [Theory]
    [InlineData("")]
    [InlineData(@"CONTOSO\")]
    public async Task PromptForCredentialsAsync_UserEntersNoUserName_ReturnsNull(string userName)
    {
        _dispatcher.Attach(_mainForm);
        var prompt = new ProxyCredentialPrompt(_dispatcher, (_, _) => (userName, "test-password"));

        var credential = await prompt.PromptForCredentialsAsync(userName: null, TestContext.Current.CancellationToken);

        Assert.Null(credential);
    }

    // The dialog blocks the thread that shows it until the user closes it. That thread is neither the caller's
    // nor a thread pool thread, and it doesn't keep the process running.
    [Fact]
    public async Task PromptForCredentialsAsync_AnyRequest_ShowsTheDialogOnABackgroundThreadOfItsOwn()
    {
        _dispatcher.Attach(_mainForm);
        (int Id, bool IsThreadPoolThread, bool IsBackground)? dialogThread = null;
        var prompt = new ProxyCredentialPrompt(_dispatcher, (_, _) =>
        {
            var thread = Thread.CurrentThread;
            dialogThread = (thread.ManagedThreadId, thread.IsThreadPoolThread, thread.IsBackground);
            return null;
        });
        var callerThreadId = Environment.CurrentManagedThreadId;

        await prompt.PromptForCredentialsAsync(userName: null, TestContext.Current.CancellationToken);

        Assert.NotNull(dialogThread);
        Assert.NotEqual(callerThreadId, dialogThread.Value.Id);
        Assert.Equal((false, true), (dialogThread.Value.IsThreadPoolThread, dialogThread.Value.IsBackground));
    }

    [Fact]
    public async Task PromptForCredentialsAsync_RequestWhileTheDialogIsOpen_GetsTheSameResultWithoutASecondDialog()
    {
        _dispatcher.Attach(_mainForm);
        var prompt = new ProxyCredentialPrompt(_dispatcher, _dialog.Show);

        var first = prompt.PromptForCredentialsAsync(userName: null, TestContext.Current.CancellationToken);
        await _dialog.Opened.WaitAsync(TestContext.Current.CancellationToken);
        var second = prompt.PromptForCredentialsAsync(userName: null, TestContext.Current.CancellationToken);
        _dialog.Close();

        Assert.NotNull(await first);
        Assert.Same(await first, await second);
        Assert.Equal(1, _dialog.ShowCount);
    }

    [Fact]
    public async Task PromptForCredentialsAsync_RequestAfterTheDialogCloses_ShowsTheDialogAgain()
    {
        _dispatcher.Attach(_mainForm);
        var prompt = new ProxyCredentialPrompt(_dispatcher, _dialog.Show);
        _dialog.Close();

        await prompt.PromptForCredentialsAsync(userName: null, TestContext.Current.CancellationToken);
        await prompt.PromptForCredentialsAsync(userName: null, TestContext.Current.CancellationToken);

        Assert.Equal(2, _dialog.ShowCount);
    }

    // The dialog can't be closed from code. What the user enters is kept even if the request that opened the
    // dialog is aborted meanwhile.
    [Fact]
    public async Task PromptForCredentialsAsync_RequestCanceledWhileTheDialogIsOpen_StillReturnsTheCredentials()
    {
        _dispatcher.Attach(_mainForm);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var prompt = new ProxyCredentialPrompt(_dispatcher, _dialog.Show);

        var prompting = prompt.PromptForCredentialsAsync(userName: null, cancellation.Token);
        await _dialog.Opened.WaitAsync(TestContext.Current.CancellationToken);
        await cancellation.CancelAsync();
        _dialog.Close();

        var credential = await prompting;
        Assert.Equal(FakeDialog.UserName, credential?.UserName);
    }

    [Fact]
    public async Task PromptForCredentialsAsync_RequestAlreadyCanceled_IsCanceledWithoutShowingTheDialog()
    {
        _dispatcher.Attach(_mainForm);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var prompt = new ProxyCredentialPrompt(_dispatcher, _dialog.Show);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => prompt.PromptForCredentialsAsync(userName: null, cancellation.Token));

        Assert.Equal(0, _dialog.ShowCount);
    }

    [Theory]
    [InlineData("test-user", "test-password")]
    [InlineData(@"CONTOSO\test-user", "päss wörd ✓")]
    [InlineData("test-user@contoso.test", "")]
    public void UnpackAuthenticationBuffer_BufferFromPackAuthenticationBuffer_ReturnsTheUserNameAndThePassword(
        string userName,
        string password)
    {
        var buffer = ProxyCredentialPrompt.PackAuthenticationBuffer(userName, password);

        var unpacked = ProxyCredentialPrompt.UnpackAuthenticationBuffer(buffer);

        Assert.Equal((userName, password), unpacked);
    }

    /// <summary>
    /// Stands in for the Windows credential dialog. Like the dialog, it blocks the thread that shows it until
    /// it's closed, and then it returns what the user entered.
    /// </summary>
    private sealed class FakeDialog : IDisposable
    {
        public const string UserName = "test-user";

        private readonly TaskCompletionSource _opened = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly ManualResetEventSlim _closed = new();
        private int _showCount;

        /// <summary>
        /// Gets a task that completes when the dialog is shown for the first time.
        /// </summary>
        public Task Opened => _opened.Task;

        public int ShowCount => Volatile.Read(ref _showCount);

        public (string UserName, string Password)? Show(nint ownerHandle, string? userName)
        {
            Interlocked.Increment(ref _showCount);
            _opened.TrySetResult();

            if (!_closed.Wait(TimeSpan.FromSeconds(30)))
            {
                throw new TimeoutException("Nothing closed the dialog.");
            }

            return (UserName, "test-password");
        }

        /// <summary>
        /// Closes the dialog, as a user does after entering the credentials. A dialog that is shown later
        /// closes at once.
        /// </summary>
        public void Close()
        {
            _closed.Set();
        }

        public void Dispose()
        {
            _closed.Dispose();
        }
    }
}

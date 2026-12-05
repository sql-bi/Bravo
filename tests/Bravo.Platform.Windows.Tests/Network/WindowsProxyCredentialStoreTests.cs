using System;
using System.ComponentModel;
using System.Net;
using Bravo.Core.Errors;
using Bravo.Platform.Windows.Network;
using Windows.Win32.Security.Credentials;
using Xunit;

namespace Bravo.Platform.Windows.Tests.Network;

/// <summary>
/// Every test reads or writes Windows Credential Manager, under a target name of its own, so the tests run
/// only on a GitHub Actions runner.
/// </summary>
public sealed class WindowsProxyCredentialStoreTests : IDisposable
{
    // A user name and a password that belong to no real account.
    private const string UserName = "test-user";
    private const string Password = "päss wörd ✓";

    private readonly string _targetName = $"Bravo.Tests/{Guid.NewGuid():N}/proxy";
    private readonly RecordingLogger<WindowsProxyCredentialStore> _logger = new();
    private readonly WindowsProxyCredentialStore? _store;

    public WindowsProxyCredentialStoreTests()
    {
        if (IsGitHubActionsRunner())
        {
            var options = new WindowsProxyCredentialStoreOptions { TargetName = _targetName };
            _store = new WindowsProxyCredentialStore(options, _logger);
        }
    }

    public void Dispose()
    {
        _store?.Remove();
    }

    [Fact]
    public void AddOrUpdate_ThenGetCredential_ReturnsTheCredentials()
    {
        var store = GetStoreOrSkip();
        store.AddOrUpdate(new NetworkCredential(UserName, Password, "CONTOSO"));

        var credential = store.GetCredential();

        Assert.NotNull(credential);
        Assert.Equal((UserName, "CONTOSO", Password), (credential.UserName, credential.Domain, credential.Password));
    }

    [Fact]
    public void AddOrUpdate_Twice_KeepsTheLastCredentials()
    {
        var store = GetStoreOrSkip();
        store.AddOrUpdate(new NetworkCredential("first-user", "first-password"));
        store.AddOrUpdate(new NetworkCredential(UserName, Password));

        var credential = store.GetCredential();

        Assert.Equal((UserName, Password), (credential?.UserName, credential?.Password));
    }

    // Every released version reads and writes this format: the user name with its domain as one string, and
    // the password as UTF-16 characters without a null terminator.
    [Fact]
    public void AddOrUpdate_AnyCredentials_StoresThePasswordAsUtf16WithoutATerminator()
    {
        var store = GetStoreOrSkip();
        store.AddOrUpdate(new NetworkCredential(UserName, Password, "CONTOSO"));

        var stored = WindowsProxyCredentialStore.ReadCredential(_targetName);

        Assert.Equal(($@"CONTOSO\{UserName}", Password), (stored?.UserName, stored?.Password));
    }

    // Windows keeps the credentials on this computer. They don't roam to the other computers that the user
    // signs in to.
    [Fact]
    public void AddOrUpdate_AnyCredentials_StoresThemOnThisComputerOnly()
    {
        var store = GetStoreOrSkip();
        store.AddOrUpdate(new NetworkCredential(UserName, Password));

        var stored = WindowsProxyCredentialStore.ReadCredential(_targetName);

        Assert.Equal(CRED_PERSIST.CRED_PERSIST_LOCAL_MACHINE, stored?.Persist);
    }

    // The credentials are written by cmdkey, a Windows tool, and not by the code that reads them.
    [Fact]
    public void GetCredential_CredentialsWrittenByAnotherProgram_ReturnsThem()
    {
        var store = GetStoreOrSkip();
        CredentialCommand.Write(_targetName, UserName, "test-password");

        var credential = store.GetCredential();

        Assert.Equal((UserName, "test-password"), (credential?.UserName, credential?.Password));
    }

    [Fact]
    public void GetCredential_NoCredentials_ReturnsNullAndLogsNothing()
    {
        var store = GetStoreOrSkip();

        var credential = store.GetCredential();

        Assert.Null(credential);
        Assert.Empty(_logger.Records);
    }

    [Fact]
    public void Remove_StoredCredentialsAndThenNone_LeavesNone()
    {
        var store = GetStoreOrSkip();
        store.AddOrUpdate(new NetworkCredential(UserName, Password));

        store.Remove();
        store.Remove();

        Assert.Null(store.GetCredential());
    }

    // Windows Credential Manager can't store a password this long. The user gets an error, and nothing else
    // fails.
    [Fact]
    public void AddOrUpdate_PasswordTooLongForWindows_ThrowsProxyCredentialsStoreFailed()
    {
        var store = GetStoreOrSkip();
        var tooLong = new string('p', 2 * 1024);

        var exception = Assert.Throws<BravoException>(() => store.AddOrUpdate(new NetworkCredential(UserName, tooLong)));

        Assert.Equal(ErrorCode.ProxyCredentialsStoreFailed, exception.Code);
        Assert.IsType<Win32Exception>(exception.InnerException);
    }

    private static bool IsGitHubActionsRunner()
    {
        return Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";
    }

    private WindowsProxyCredentialStore GetStoreOrSkip()
    {
        Assert.SkipUnless(
            _store is not null,
            "This test reads or writes Windows Credential Manager, so it runs only on a GitHub Actions runner.");

        return _store!;
    }
}

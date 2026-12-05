using System.ComponentModel;
using Bravo.Platform.Windows.Network;
using Microsoft.Extensions.Logging;
using Windows.Win32.Security.Credentials;
using Xunit;

namespace Bravo.Platform.Windows.Tests.Network;

/// <summary>
/// A read of Windows Credential Manager can't be made to fail, so a function of the test stands in for it. No
/// test reads or writes Windows Credential Manager.
/// </summary>
public sealed class WindowsProxyCredentialStoreReadTests
{
    // Windows error codes: ERROR_ACCESS_DENIED and ERROR_NO_SUCH_LOGON_SESSION.
    private const int AccessDenied = 5;
    private const int NoSuchLogonSession = 1312;

    private readonly RecordingLogger<WindowsProxyCredentialStore> _logger = new();
    private readonly WindowsProxyCredentialStore _store;

    // The error that the next read fails with, or 0 for a read that finds the stored credentials.
    private int _readError;

    public WindowsProxyCredentialStoreReadTests()
    {
        var options = new WindowsProxyCredentialStoreOptions { TargetName = "Bravo.Tests/proxy" };
        _store = new WindowsProxyCredentialStore(options, _logger, ReadCredential);
    }

    [Fact]
    public void GetCredential_StoredUserNameWithADomain_ReturnsTheDomainAndTheUserNameAsSeparateValues()
    {
        var credential = _store.GetCredential();

        Assert.NotNull(credential);
        Assert.Equal(("test-user", "CONTOSO", "test-password"), (credential.UserName, credential.Domain, credential.Password));
        Assert.Empty(_logger.Records);
    }

    // The store is read while a request authenticates to a proxy server. The request continues without the
    // credentials.
    [Fact]
    public void GetCredential_ReadFails_ReturnsNullAndLogsAWarning()
    {
        _readError = AccessDenied;

        var credential = _store.GetCredential();

        Assert.Null(credential);
        var record = Assert.Single(_logger.Records);
        Assert.Equal(LogLevel.Warning, record.Level);
        Assert.Equal(AccessDenied, Assert.IsType<Win32Exception>(record.Exception).NativeErrorCode);
    }

    // .NET reads the credentials for every authentication challenge.
    [Fact]
    public void GetCredential_ReadFailsAgainWithTheSameError_LogsNoOtherWarning()
    {
        _readError = AccessDenied;

        _ = _store.GetCredential();
        _ = _store.GetCredential();

        Assert.Single(_logger.Records);
    }

    [Fact]
    public void GetCredential_ReadFailsWithAnotherError_LogsAnotherWarning()
    {
        _readError = AccessDenied;
        _ = _store.GetCredential();
        _readError = NoSuchLogonSession;

        _ = _store.GetCredential();

        Assert.Equal(2, _logger.Records.Count);
    }

    [Fact]
    public void GetCredential_ReadFailsAgainAfterItSucceeded_LogsAnotherWarning()
    {
        _readError = AccessDenied;
        _ = _store.GetCredential();
        _readError = 0;
        _ = _store.GetCredential();
        _readError = AccessDenied;

        _ = _store.GetCredential();

        Assert.Equal(2, _logger.Records.Count);
    }

    // Stands in for the read of Windows Credential Manager.
    private WindowsProxyCredentialStore.StoredCredential? ReadCredential(string targetName)
    {
        if (_readError != 0)
        {
            throw new Win32Exception(_readError);
        }

        return new(@"CONTOSO\test-user", "test-password", CRED_PERSIST.CRED_PERSIST_LOCAL_MACHINE);
    }
}

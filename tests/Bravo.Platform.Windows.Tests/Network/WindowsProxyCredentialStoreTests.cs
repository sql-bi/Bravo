using System;
using System.ComponentModel;
using System.Net;
using Bravo.Core.Errors;
using Bravo.Platform.Windows.Interop;
using Bravo.Platform.Windows.Network;
using Xunit;

namespace Bravo.Platform.Windows.Tests.Network;

public sealed class WindowsProxyCredentialStoreTests
{
    // A test user name and a test password that belong to no real account.
    private const string UserName = "test-user";
    private const string Password = "päss wörd ✓";

    [Fact]
    public void Write_ThenRead_GivesTheCredentialsBack()
    {
        HostedRunner.SkipElsewhere("in the Windows Credential Manager");
        var targetName = NewTargetName();
        var store = CreateStore(targetName);
        try
        {
            store.Write(new NetworkCredential(UserName, Password, "CONTOSO"));

            var read = store.Read();

            Assert.NotNull(read);
            Assert.Equal((UserName, "CONTOSO", Password), (read.UserName, read.Domain, read.Password));
        }
        finally
        {
            CredentialStoreInterop.DeleteGeneric(targetName);
        }
    }

    [Fact]
    public void Write_Twice_KeepsTheLastCredentials()
    {
        HostedRunner.SkipElsewhere("in the Windows Credential Manager");
        var targetName = NewTargetName();
        var store = CreateStore(targetName);
        try
        {
            store.Write(new NetworkCredential("first-user", "first-password"));
            store.Write(new NetworkCredential(UserName, Password));

            var read = store.Read();

            Assert.Equal((UserName, Password), (read?.UserName, read?.Password));
        }
        finally
        {
            CredentialStoreInterop.DeleteGeneric(targetName);
        }
    }

    // The format that 1.0.x writes and reads: the user name as a string, and the password as UTF-16 without a null
    // terminator.
    [Fact]
    public void Write_AnyCredentials_KeepsThePasswordAsItsUtf16Characters()
    {
        HostedRunner.SkipElsewhere("in the Windows Credential Manager");
        var targetName = NewTargetName();
        try
        {
            CreateStore(targetName).Write(new NetworkCredential(UserName, Password));

            var kept = CredentialStoreInterop.ReadGeneric(targetName);

            Assert.Equal((UserName, Password), kept);
        }
        finally
        {
            CredentialStoreInterop.DeleteGeneric(targetName);
        }
    }

    // The credentials are written by cmdkey, a Windows tool, and not by the code that reads them.
    [Fact]
    public void Read_CredentialsThatAnotherProgramWrote_AreRead()
    {
        HostedRunner.SkipElsewhere("in the Windows Credential Manager");
        var targetName = NewTargetName();
        try
        {
            CredentialCommand.Write(targetName, UserName, "test-password");

            var read = CreateStore(targetName).Read();

            Assert.Equal((UserName, "test-password"), (read?.UserName, read?.Password));
        }
        finally
        {
            CredentialStoreInterop.DeleteGeneric(targetName);
        }
    }

    [Fact]
    public void Read_NoCredentials_IsNull()
    {
        HostedRunner.SkipElsewhere("in the Windows Credential Manager");
        var logger = new RecordingLogger<WindowsProxyCredentialStore>();
        var store = new WindowsProxyCredentialStore(NewTargetName(), logger);

        var read = store.Read();

        Assert.Null(read);
        Assert.Empty(logger.Entries);
    }

    [Fact]
    public void Delete_KeptCredentialsAndThenNone_LeavesNone()
    {
        HostedRunner.SkipElsewhere("in the Windows Credential Manager");
        var targetName = NewTargetName();
        var store = CreateStore(targetName);
        try
        {
            store.Write(new NetworkCredential(UserName, Password));

            store.Delete();
            store.Delete();

            Assert.Null(store.Read());
        }
        finally
        {
            CredentialStoreInterop.DeleteGeneric(targetName);
        }
    }

    // The password is longer than the Windows Credential Manager can store: the user is shown an error, and nothing
    // else fails.
    [Fact]
    public void Write_CredentialsThatWindowsDoesNotKeep_ThrowsTheForeseenError()
    {
        HostedRunner.SkipElsewhere("in the Windows Credential Manager");
        var targetName = NewTargetName();
        var store = CreateStore(targetName);
        try
        {
            var tooLong = new string('p', 2 * 1024);

            var exception = Assert.Throws<BravoException>(() => store.Write(new NetworkCredential(UserName, tooLong)));

            Assert.Equal(ErrorCode.ProxyCredentialsStoreFailed, exception.Code);
            Assert.IsType<Win32Exception>(exception.InnerException);
        }
        finally
        {
            CredentialStoreInterop.DeleteGeneric(targetName);
        }
    }

    private static string NewTargetName()
    {
        return $"Bravo.Tests/{Guid.NewGuid():N}/proxy";
    }

    private static WindowsProxyCredentialStore CreateStore(string targetName)
    {
        return new WindowsProxyCredentialStore(targetName, new RecordingLogger<WindowsProxyCredentialStore>());
    }
}

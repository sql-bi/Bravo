using Bravo.Desktop.Interop;
using Xunit;

namespace Bravo.Desktop.Tests.Interop;

/// <summary>
/// The authentication buffers of the credential dialog are packed and unpacked in memory: no dialog is shown, and
/// no credentials are stored.
/// </summary>
public sealed class CredentialDialogInteropTests
{
    [Theory]
    [InlineData("test-user", "test-password")]
    [InlineData(@"CONTOSO\test-user", "päss wörd ✓")]
    [InlineData("test-user@contoso.test", "")]
    public void Unpack_BlockThatPackWrote_GivesTheUserNameAndThePasswordBack(string userName, string password)
    {
        var block = CredentialDialogInterop.Pack(userName, password);

        var unpacked = CredentialDialogInterop.Unpack(block);

        Assert.Equal((userName, password), unpacked);
    }
}

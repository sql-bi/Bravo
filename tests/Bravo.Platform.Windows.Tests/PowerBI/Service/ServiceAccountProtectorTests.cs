using System;
using System.Security.Cryptography;
using System.Text;
using Bravo.Platform.Windows.PowerBI.Service;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Service;

public sealed class ServiceAccountProtectorTests
{
    // Bravo must go on reading the accounts that it has already saved, so the test doesn't take this from the code.
    private static readonly byte[] s_entropy = Encoding.UTF8.GetBytes("Bravo for Power BI account");

    private static readonly byte[] s_data = Encoding.UTF8.GetBytes("refresh-token-of-user@contoso.com");

    private readonly ServiceAccountProtector _protector = new();

    [Fact]
    public void Protect_EncryptsData()
    {
        var protectedData = _protector.Protect(s_data);

        Assert.Equal(-1, protectedData.AsSpan().IndexOf("contoso"u8));
        Assert.Equal(s_data, _protector.Unprotect(protectedData));
        // Only the user can decrypt the data, and not every user of the computer.
        Assert.Equal(s_data, ProtectedData.Unprotect(protectedData, s_entropy, DataProtectionScope.CurrentUser));
        // A program that doesn't look for Bravo's data can't decrypt it.
        Assert.ThrowsAny<CryptographicException>(
            () => ProtectedData.Unprotect(protectedData, null, DataProtectionScope.CurrentUser));
    }

    [Fact]
    public void Unprotect_ThrowsForDamagedData()
    {
        var protectedData = _protector.Protect(s_data);
        protectedData[^1] ^= 0xFF;

        Assert.ThrowsAny<CryptographicException>(() => _protector.Unprotect(protectedData));
        Assert.ThrowsAny<CryptographicException>(() => _protector.Unprotect(s_data));
        Assert.ThrowsAny<CryptographicException>(() => _protector.Unprotect([]));
    }
}

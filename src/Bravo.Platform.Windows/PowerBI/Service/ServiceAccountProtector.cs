using System.Security.Cryptography;
using Bravo.Core.PowerBI.Service;

namespace Bravo.Platform.Windows.PowerBI.Service;

internal sealed class ServiceAccountProtector : IServiceAccountProtector
{
    // It isn't a secret, because anyone can read it here. It only stops other programs of the same user that try to
    // decrypt whatever they find. Never change it, or Bravo can't read the accounts that it has already saved.
    private static readonly byte[] s_entropy = "Bravo for Power BI account"u8.ToArray();

    public byte[] Protect(byte[] data)
    {
        return ProtectedData.Protect(data, s_entropy, DataProtectionScope.CurrentUser);
    }

    public byte[] Unprotect(byte[] data)
    {
        return ProtectedData.Unprotect(data, s_entropy, DataProtectionScope.CurrentUser);
    }
}

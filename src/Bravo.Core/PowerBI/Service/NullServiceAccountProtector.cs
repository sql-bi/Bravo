namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// An implementation of <see cref="IServiceAccountProtector"/> that doesn't encrypt anything. Use it only together with
/// an <see cref="IServiceAuthenticator"/> that never signs in a real account.
/// </summary>
internal sealed class NullServiceAccountProtector : IServiceAccountProtector
{
    public byte[] Protect(byte[] data)
    {
        return data;
    }

    public byte[] Unprotect(byte[] data)
    {
        return data;
    }
}

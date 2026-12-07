using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Networking.WinInet;
using Xunit;

namespace Bravo.Desktop.Tests.Network;

/// <summary>
/// Changes the proxy settings of the user's LAN connection, which Windows provides to every application,
/// including .NET. Disposing the instance restores the settings that it found.
/// </summary>
/// <remarks>
/// Use it only in a test that runs on a GitHub Actions runner, which is discarded after the run. Never change
/// the proxy settings of a developer machine.
/// </remarks>
internal sealed class InternetSettings : IDisposable
{
    private readonly Values _found;

    private InternetSettings(Values found)
    {
        _found = found;
    }

    /// <summary>
    /// Sets a proxy server for <c>http</c> URLs only, so that an HTTPS request from any other program on the
    /// machine still goes directly to its server.
    /// </summary>
    /// <param name="port">The port of a proxy server on the loopback address.</param>
    public static InternetSettings UseProxy(int port)
    {
        var flags = TestPInvoke.PROXY_TYPE_DIRECT | TestPInvoke.PROXY_TYPE_PROXY;

        return Change(new Values(flags, $"http=127.0.0.1:{port}", Bypass: null, Script: null));
    }

    /// <summary>
    /// Sets a proxy auto-configuration (PAC) script.
    /// </summary>
    public static InternetSettings UseScript(Uri script)
    {
        var flags = TestPInvoke.PROXY_TYPE_DIRECT | TestPInvoke.PROXY_TYPE_AUTO_PROXY_URL;

        return Change(new Values(flags, Server: null, Bypass: null, script.AbsoluteUri));
    }

    public void Dispose()
    {
        Write(_found);
    }

    private static InternetSettings Change(Values values)
    {
        var found = Read();
        var proxyFlags = TestPInvoke.PROXY_TYPE_PROXY | TestPInvoke.PROXY_TYPE_AUTO_PROXY_URL;
        Assert.True((found.Flags & proxyFlags) == 0, "The machine already has a proxy server or a PAC script, which the test doesn't replace.");

        Write(values);

        return new InternetSettings(found);
    }

    private static unsafe Values Read()
    {
        var options = stackalloc INTERNET_PER_CONN_OPTIONW[4];
        options[0].dwOption = INTERNET_PER_CONN.INTERNET_PER_CONN_FLAGS;
        options[1].dwOption = INTERNET_PER_CONN.INTERNET_PER_CONN_PROXY_SERVER;
        options[2].dwOption = INTERNET_PER_CONN.INTERNET_PER_CONN_PROXY_BYPASS;
        options[3].dwOption = INTERNET_PER_CONN.INTERNET_PER_CONN_AUTOCONFIG_URL;
        var list = CreateList(options);
        var size = list.dwSize;
        if (!TestPInvoke.InternetQueryOption(null, TestPInvoke.INTERNET_OPTION_PER_CONNECTION_OPTION, &list, ref size))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        return new Values(options[0].Value.dwValue, Take(options[1]), Take(options[2]), Take(options[3]));
    }

    private static unsafe void Write(Values values)
    {
        fixed (char* server = values.Server, bypass = values.Bypass, script = values.Script)
        {
            var options = stackalloc INTERNET_PER_CONN_OPTIONW[4];
            options[0].dwOption = INTERNET_PER_CONN.INTERNET_PER_CONN_FLAGS;
            options[0].Value.dwValue = values.Flags;
            options[1].dwOption = INTERNET_PER_CONN.INTERNET_PER_CONN_PROXY_SERVER;
            options[1].Value.pszValue = server;
            options[2].dwOption = INTERNET_PER_CONN.INTERNET_PER_CONN_PROXY_BYPASS;
            options[2].Value.pszValue = bypass;
            options[3].dwOption = INTERNET_PER_CONN.INTERNET_PER_CONN_AUTOCONFIG_URL;
            options[3].Value.pszValue = script;
            var list = CreateList(options);
            if (!TestPInvoke.InternetSetOption(null, TestPInvoke.INTERNET_OPTION_PER_CONNECTION_OPTION, &list, list.dwSize))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }
        }
    }

    // A list without a connection name applies to the LAN connection.
    private static unsafe INTERNET_PER_CONN_OPTION_LISTW CreateList(INTERNET_PER_CONN_OPTIONW* options)
    {
        return new INTERNET_PER_CONN_OPTION_LISTW
        {
            dwSize = (uint)sizeof(INTERNET_PER_CONN_OPTION_LISTW),
            dwOptionCount = 4,
            pOptions = options,
        };
    }

    // Windows allocates the string that it returns for an option, and the caller must free it.
    private static unsafe string? Take(INTERNET_PER_CONN_OPTIONW option)
    {
        var text = option.Value.pszValue;
        if (text.Value is null)
        {
            return null;
        }

        var value = text.ToString();
        _ = TestPInvoke.GlobalFree((HGLOBAL)(nint)text.Value);

        return value;
    }

    private sealed record Values(uint Flags, string? Server, string? Bypass, string? Script);
}

using System;
using System.Diagnostics;
using Xunit;

namespace Bravo.Platform.Windows.Tests.Network;

/// <summary>
/// <c>cmdkey</c>, the Windows command-line tool that stores and deletes credentials in the Windows Credential
/// Manager. A test writes credentials with it, so that the writer is not the code under test, which reads them.
/// The <c>Bravo.Desktop</c> tests compile the same file.
/// </summary>
internal static class CredentialCommand
{
    /// <summary>
    /// Stores generic credentials under a target name, replacing any existing ones.
    /// </summary>
    public static void Write(string targetName, string userName, string password)
    {
        var (exitCode, output) = Run($"/generic:\"{targetName}\" /user:{userName} /pass:{password}");

        Assert.True(exitCode == 0, $"cmdkey ended with {exitCode}: {output}");
    }

    /// <summary>
    /// Deletes the credentials stored under a target name. Does nothing if there are none.
    /// </summary>
    public static void Delete(string targetName)
    {
        _ = Run($"/delete:\"{targetName}\"");
    }

    // cmdkey parses its command line itself, not as a list of arguments: a target name with spaces is quoted
    // after the colon of its switch, as in /generic:"target name", and not as a whole argument.
    private static (int ExitCode, string Output) Run(string arguments)
    {
        var start = new ProcessStartInfo(Environment.ExpandEnvironmentVariables(@"%SystemRoot%\System32\cmdkey.exe"), arguments)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
        };
        using var process = Process.Start(start);
        Assert.NotNull(process);
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();

        return (process.ExitCode, output.Trim());
    }
}

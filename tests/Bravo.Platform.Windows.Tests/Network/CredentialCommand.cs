using System;
using System.Diagnostics;
using Xunit;

namespace Bravo.Platform.Windows.Tests.Network;

/// <summary>
/// Runs <c>cmdkey</c>, the Windows command-line tool that stores and deletes credentials in Windows Credential
/// Manager. A test writes credentials with it so that the writer isn't the code under test, which reads them.
/// </summary>
internal static class CredentialCommand
{
    /// <summary>
    /// Stores generic credentials under the specified target name, replacing any existing ones.
    /// </summary>
    public static void Write(string targetName, string userName, string password)
    {
        // cmdkey parses its command line itself instead of taking a list of arguments. A target name with
        // spaces must be quoted after the colon of its switch, as in /generic:"target name", not as a whole
        // argument.
        var (exitCode, output) = Run($"/generic:\"{targetName}\" /user:{userName} /pass:{password}");

        Assert.True(exitCode == 0, $"cmdkey exited with code {exitCode}: {output}");
    }

    /// <summary>
    /// Deletes the credentials stored under the specified target name. Does nothing if there are none.
    /// </summary>
    public static void Delete(string targetName)
    {
        _ = Run($"/delete:\"{targetName}\"");
    }

    private static (int ExitCode, string Output) Run(string arguments)
    {
        var startInfo = new ProcessStartInfo(Environment.ExpandEnvironmentVariables(@"%SystemRoot%\System32\cmdkey.exe"), arguments)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
        };
        using var process = Process.Start(startInfo);
        Assert.NotNull(process);
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();

        return (process.ExitCode, output.Trim());
    }
}

using System;
using Xunit;

namespace Bravo.Platform.Windows.Tests;

/// <summary>
/// The only machine that a test may write to: a GitHub Actions runner, which is discarded after the run. The
/// <c>Bravo.Desktop</c> tests compile the same file.
/// </summary>
internal static class HostedRunner
{
    /// <summary>
    /// Skips the test on any other machine, so that no test writes to the settings, the policies or the credentials
    /// of a developer.
    /// </summary>
    /// <param name="whatTheTestWrites">What the test writes, as it appears in the skip reason.</param>
    public static void SkipElsewhere(string whatTheTestWrites)
    {
        Assert.SkipUnless(
            Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true",
            $"It writes {whatTheTestWrites}: it runs on a runner of GitHub Actions only.");
    }
}

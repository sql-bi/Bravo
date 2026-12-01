using Bravo.Desktop.Telemetry;
using Xunit;

// Bravo.Setup.Tests, the tests of the custom action library of the installer, also compiles this file, as C# 7.3,
// which has no file-scoped namespaces. The application and the library each compile TelemetryIdentity, and each
// computes the SHA-256 hash in its own way.
#pragma warning disable IDE0161
namespace Bravo.Desktop.Tests.Telemetry
{
    /// <summary>
    /// The test vectors of 1.0.x: the first user ID is the one that the installer tests expect for the same
    /// account. The same user on the same computer has the same IDs in every version.
    /// </summary>
    public sealed class TelemetryIdentityTests
    {
        [Theory]
        [InlineData("LAPTOP-12C9A7VU", "SYSTEM", "e4f87d099028e128ea2b413f4fa6fc741426bef314de588b0920e89f22015bd0")]
        [InlineData("PC-01", "José", "96261479daabd935414895fb48c143ec3d653fc69f0f58d5b108aa2a17784805")]
        public void UserId_IsTheHashOfTheComputerAndTheUserOf10x(string machineName, string userName, string expected)
        {
            var userId = TelemetryIdentity.UserId(machineName, userName);

            Assert.Equal(expected, userId);
        }

        // The SHA-256 of the UTF-8 bytes of the name, in lowercase hexadecimal digits.
        [Theory]
        [InlineData("LAPTOP-12C9A7VU", "caaaedeae4418d9d85ff709d95845fe47b6055ceefaacf9072d583129f6d71f7")]
        [InlineData("Bravo", "8123f58e72483f148509ae2da7feda62076dbe2ae3a045323bea4458a62d0952")]
        [InlineData("", "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855")]
        public void RoleInstance_IsTheHashOfTheComputerOf10x(string machineName, string expected)
        {
            var roleInstance = TelemetryIdentity.RoleInstance(machineName);

            Assert.Equal(expected, roleInstance);
        }
    }
}
#pragma warning restore IDE0161

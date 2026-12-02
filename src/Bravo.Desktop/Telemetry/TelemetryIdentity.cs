using System;
using System.Security.Cryptography;
using System.Text;

// Bravo.Setup, the custom action library of the installer, also compiles this file, as C# 7.3, which has no
// file-scoped namespaces.
#pragma warning disable IDE0161
namespace Bravo.Desktop.Telemetry
{
    // The user ID is computed as in 1.0.x, so a user on a computer has the same user ID in every version.
    /// <summary>
    /// The hashes that telemetry sends in place of the computer name and the user name.
    /// </summary>
    /// <remarks>
    /// The application and the installer both compute them with this class.
    /// </remarks>
    internal static class TelemetryIdentity
    {
        /// <summary>
        /// Returns the anonymous user ID: the hash of <c>machineName\userName</c>.
        /// </summary>
        public static string UserId(string machineName, string userName)
        {
            return Hash(machineName + @"\" + userName);
        }

        /// <summary>
        /// Returns the hash of <paramref name="machineName"/>, which is sent as the role instance and as the node
        /// name in place of the host name of the computer.
        /// </summary>
        public static string RoleInstance(string machineName)
        {
            return Hash(machineName);
        }

        /// <summary>
        /// Returns the SHA-256 hash of the UTF-8 bytes of the text, as lowercase hexadecimal digits.
        /// </summary>
        private static string Hash(string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
#if NETFRAMEWORK
            // SHA256Cng is the Windows CNG implementation. In a custom action, SHA256.Create() returns the managed
            // implementation, which throws on a computer where the FIPS policy of Windows is enabled.
            using (var sha256 = new SHA256Cng())
            {
                return BitConverter.ToString(sha256.ComputeHash(bytes)).Replace("-", string.Empty).ToLowerInvariant();
            }
#else
            return Convert.ToHexStringLower(SHA256.HashData(bytes));
#endif
        }
    }
}
#pragma warning restore IDE0161

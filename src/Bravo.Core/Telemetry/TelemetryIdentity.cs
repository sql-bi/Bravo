using System;
using System.Security.Cryptography;
using System.Text;

// The installer's custom action library also compiles this file, as C# 7.3, which doesn't support file-scoped
// namespaces.
#pragma warning disable IDE0161
namespace Bravo.Core.Telemetry
{
    /// <summary>
    /// Computes the hashes that telemetry sends in place of the computer name and the user name.
    /// </summary>
    /// <remarks>
    /// Every released version computes the user ID the same way, so a user on a computer has the same user ID
    /// in every version. The application and the installer both use this class.
    /// </remarks>
    internal static class TelemetryIdentity
    {
        /// <summary>
        /// Gets the anonymous user ID, which is the hash of <c>machineName\userName</c>.
        /// </summary>
        public static string GetUserId(string machineName, string userName)
        {
            return Hash(machineName + @"\" + userName);
        }

        /// <summary>
        /// Gets the computer name hash. Telemetry sends it as the role instance and the node name, where the
        /// Application Insights SDK would otherwise send the host name.
        /// </summary>
        public static string GetRoleInstance(string machineName)
        {
            return Hash(machineName);
        }

        // Returns the SHA-256 hash of the UTF-8 encoded text as lowercase hexadecimal digits.
        private static string Hash(string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
#if NETFRAMEWORK
            // Use the Windows CNG implementation. In a custom action, SHA256.Create() returns the managed
            // implementation, which throws on a computer where the Windows FIPS policy is enabled.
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

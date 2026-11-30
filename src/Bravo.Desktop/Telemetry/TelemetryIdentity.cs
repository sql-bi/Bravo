using System;
using System.Security.Cryptography;
using System.Text;

// The library of the installer compiles this file as well, in C# 7.3, which has no file-scoped namespace.
#pragma warning disable IDE0161
namespace Bravo.Desktop.Telemetry
{
    /// <summary>
    /// The identifiers that telemetry sends in place of the names of the computer and of the user, computed as
    /// 1.0.x computes them: one user on one computer is the same user in every version, to the application and to
    /// the installer.
    /// </summary>
    internal static class TelemetryIdentity
    {
        /// <summary>
        /// The same for every run of one user on one computer; it tells neither name.
        /// </summary>
        public static string UserId(string machineName, string userName)
        {
            return Hash(machineName + @"\" + userName);
        }

        /// <summary>
        /// In place of the name of the computer, which the SDK would send.
        /// </summary>
        public static string RoleInstance(string machineName)
        {
            return Hash(machineName);
        }

        // The SHA-256 of the text in UTF-8, as lowercase hexadecimal digits.
        private static string Hash(string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
#if NETFRAMEWORK
            // The implementation of Windows: in an action of the installer SHA256.Create() gives the managed one,
            // which throws where the policy allows only FIPS algorithms.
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

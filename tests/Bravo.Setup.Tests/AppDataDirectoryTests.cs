using System;
using System.IO;
using System.Linq;
using Xunit;

namespace Bravo.Setup.Tests
{
    /// <summary>
    /// The test's temporary directory stands in for the user's local application data folder.
    /// </summary>
    public sealed class AppDataDirectoryTests : IDisposable
    {
        private readonly TemporaryDirectory _localAppDataFolder = new TemporaryDirectory();

        public void Dispose()
        {
            _localAppDataFolder.Dispose();
        }

        // A development build stores its data in Bravo.Development.
        [Fact]
        public void Delete_LocalAppDataFolder_DeletesTheDataDirectoryAndNothingElse()
        {
            Directory.CreateDirectory(_localAppDataFolder.Combine("Bravo", "WebView2", "EBWebView"));
            File.WriteAllText(_localAppDataFolder.Combine("Bravo", "usersettings.json"), "{}");
            File.WriteAllText(_localAppDataFolder.Combine("Bravo", "WebView2", "EBWebView", "Local State"), "{}");
            Directory.CreateDirectory(_localAppDataFolder.Combine("Bravo.Development"));
            File.WriteAllText(_localAppDataFolder.Combine("another-application.txt"), "");

            AppDataDirectory.Delete(_localAppDataFolder.Path);

            var remaining = new[] { _localAppDataFolder.Combine("Bravo.Development"), _localAppDataFolder.Combine("another-application.txt") };
            Assert.Equal(remaining, Directory.GetFileSystemEntries(_localAppDataFolder.Path).OrderBy(path => path, StringComparer.Ordinal));
        }

        // Windows Installer ends a folder path with a backslash.
        [Fact]
        public void Delete_PathThatEndsWithABackslash_DeletesTheDataDirectory()
        {
            Directory.CreateDirectory(_localAppDataFolder.Combine("Bravo"));

            AppDataDirectory.Delete(_localAppDataFolder.Path + @"\");

            Assert.Empty(Directory.GetFileSystemEntries(_localAppDataFolder.Path));
        }

        [Fact]
        public void Delete_NoDataDirectory_DoesNothing()
        {
            File.WriteAllText(_localAppDataFolder.Combine("another-application.txt"), "");

            AppDataDirectory.Delete(_localAppDataFolder.Path);

            Assert.Equal(new[] { _localAppDataFolder.Combine("another-application.txt") }, Directory.GetFileSystemEntries(_localAppDataFolder.Path));
        }

        // A file that a process holds open can't be deleted.
        [Fact]
        public void Delete_DataDirectoryWithAFileInUse_ThrowsAndKeepsTheFile()
        {
            Directory.CreateDirectory(_localAppDataFolder.Combine("Bravo"));
            var lockedFilePath = _localAppDataFolder.Combine("Bravo", "in-use.txt");
            using (new FileStream(lockedFilePath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                Assert.Throws<IOException>(() => AppDataDirectory.Delete(_localAppDataFolder.Path));
            }

            Assert.True(File.Exists(lockedFilePath));
        }

        // A Windows Installer property without a value gives the custom action an empty path. The data directory
        // would then be resolved against the current directory or drive.
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("AppData")]
        [InlineData(@"\AppData")]
        [InlineData("C:AppData")]
        public void Delete_PathThatIsNotFullyQualified_Throws(string localAppDataFolder)
        {
            Assert.Throws<ArgumentException>(() => AppDataDirectory.Delete(localAppDataFolder));
        }
    }
}

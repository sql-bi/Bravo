using System;
using System.IO;
using Bravo.Setup.UserData;
using Xunit;

namespace Bravo.Setup.Tests.UserData
{
    /// <summary>
    /// The temporary folder of a test stands in for the local application data folder of a user.
    /// </summary>
    public sealed class UserDataFolderTests : IDisposable
    {
        private readonly TemporaryFolder _folder = new TemporaryFolder();

        public void Dispose()
        {
            _folder.Dispose();
        }

        [Fact]
        public void Remove_RemovesTheDataFolderOfTheApplicationAndNothingElse()
        {
            Directory.CreateDirectory(_folder.Combine("Bravo", "WebView2", "EBWebView"));
            File.WriteAllText(_folder.Combine("Bravo", "usersettings.json"), "{}");
            File.WriteAllText(_folder.Combine("Bravo", "WebView2", "EBWebView", "Local State"), "{}");
            Directory.CreateDirectory(_folder.Combine("Bravo.Development"));
            File.WriteAllText(_folder.Combine("another-application.txt"), "");

            UserDataFolder.Remove(_folder.Path);

            var left = new[] { _folder.Combine("another-application.txt"), _folder.Combine("Bravo.Development") };
            Assert.Equal(left, Directory.GetFileSystemEntries(_folder.Path));
        }

        // A folder path that Windows Installer passes ends with a backslash.
        [Fact]
        public void Remove_AFolderThatEndsWithABackslash_RemovesTheDataFolder()
        {
            Directory.CreateDirectory(_folder.Combine("Bravo"));

            UserDataFolder.Remove(_folder.Path + @"\");

            Assert.Empty(Directory.GetFileSystemEntries(_folder.Path));
        }

        [Fact]
        public void Remove_NoDataFolder_DoesNothing()
        {
            File.WriteAllText(_folder.Combine("another-application.txt"), "");

            UserDataFolder.Remove(_folder.Path);

            Assert.Equal(new[] { _folder.Combine("another-application.txt") }, Directory.GetFileSystemEntries(_folder.Path));
        }

        // A file that a program holds open cannot be deleted: Remove throws, and the file stays.
        [Fact]
        public void Remove_ADataFolderWithAFileInUse_Throws()
        {
            Directory.CreateDirectory(_folder.Combine("Bravo"));
            var lockedFile = _folder.Combine("Bravo", "lock");
            using (new FileStream(lockedFile, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                Assert.Throws<IOException>(() => UserDataFolder.Remove(_folder.Path));
            }

            Assert.True(File.Exists(lockedFile));
        }

        // A Windows Installer property without a value passes no path to the custom action: the data folder would
        // then be resolved against the current directory.
        [Theory]
        [InlineData("")]
        [InlineData("AppData")]
        public void Remove_APathThatDependsOnTheCurrentFolder_Throws(string localApplicationData)
        {
            Assert.Throws<ArgumentException>(() => UserDataFolder.Remove(localApplicationData));
        }
    }
}

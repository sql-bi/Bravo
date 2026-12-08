using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Xunit;

namespace Bravo.Setup.Tests
{
    public sealed class ExternalToolRegistrationTests : IDisposable
    {
        private const string ExecutablePath = @"C:\Program Files\SQLBI\Bravo\Bravo.exe";
        private const string FileName = "bravo.pbitool.json";
        private const string IconDataPrefix = "image/png;base64,";

        private readonly TemporaryDirectory _directory = new TemporaryDirectory();

        public void Dispose()
        {
            _directory.Dispose();
        }

        [Fact]
        public void Register_AnyExecutable_WritesTheMembersThatPowerBIDesktopReads()
        {
            var tool = RegisterAndRead(_directory.Combine(FileName));

            Assert.Equal("1.0", JsonTree.ReadString(tool, "version"));
            Assert.Equal("Bravo", JsonTree.ReadString(tool, "name"));
            Assert.Equal("Bravo for Power BI", JsonTree.ReadString(tool, "description"));
            Assert.Equal(ExecutablePath, JsonTree.ReadString(tool, "path"));
            Assert.Equal("--server=\"%server%\" --database=\"%database%\"", JsonTree.ReadString(tool, "arguments"));
        }

        // The SHA-256 hash of the icon that every released version registers.
        [Fact]
        public void Register_AnyExecutable_WritesTheIconAsADataUriWithoutTheDataScheme()
        {
            var tool = RegisterAndRead(_directory.Combine(FileName));

            var iconData = JsonTree.ReadString(tool, "iconData");
            Assert.StartsWith(IconDataPrefix, iconData, StringComparison.Ordinal);
            using (var sha256 = SHA256.Create())
            {
                var hash = sha256.ComputeHash(Convert.FromBase64String(iconData.Substring(IconDataPrefix.Length)));
                Assert.Equal("4da29f0852a018dcec28c9341a9100a4e655d806f8247788e2a722d58891b2a8", BitConverter.ToString(hash).Replace("-", string.Empty).ToLowerInvariant());
            }
        }

        // People read the file too. Quotation marks and backslashes are escaped with a backslash, other characters
        // such as "à" are written unescaped, and the file has no byte order mark.
        [Fact]
        public void Register_ExecutablePathWithNonAsciiLetters_WritesUtf8WithoutAByteOrderMark()
        {
            var filePath = _directory.Combine(FileName);

            ExternalToolRegistration.Register(filePath, @"D:\Programmi\Società\Bravo.exe");

            var text = File.ReadAllText(filePath, Encoding.UTF8);
            Assert.Contains(@"""path"": ""D:\\Programmi\\Società\\Bravo.exe""", text, StringComparison.Ordinal);
            Assert.Contains(@"""arguments"": ""--server=\""%server%\"" --database=\""%database%\""""", text, StringComparison.Ordinal);
            Assert.Equal((byte)'{', File.ReadAllBytes(filePath)[0]);
        }

        [Fact]
        public void Register_DirectoryThatDoesNotExist_CreatesIt()
        {
            var filePath = _directory.Combine("Microsoft Shared", "Power BI Desktop", "External Tools", FileName);

            ExternalToolRegistration.Register(filePath, ExecutablePath);

            Assert.True(File.Exists(filePath));
        }

        [Fact]
        public void Register_ExistingFile_ReplacesIt()
        {
            var filePath = _directory.Combine(FileName);
            File.WriteAllText(filePath, @"{ ""name"": ""Bravo"", ""path"": ""C:\\Old\\Bravo.exe"" }");

            var tool = RegisterAndRead(filePath);

            Assert.Equal(ExecutablePath, JsonTree.ReadString(tool, "path"));
            Assert.Equal(new[] { filePath }, Directory.GetFiles(_directory.Path));
        }

        [Fact]
        public void Unregister_ExistingFile_DeletesItAndKeepsTheOtherTools()
        {
            var filePath = _directory.Combine(FileName);
            var otherFilePath = _directory.Combine("other.pbitool.json");
            ExternalToolRegistration.Register(filePath, ExecutablePath);
            File.WriteAllText(otherFilePath, "{}");

            ExternalToolRegistration.Unregister(filePath);

            Assert.Equal(new[] { otherFilePath }, Directory.GetFiles(_directory.Path));
        }

        [Theory]
        [InlineData(FileName)]
        [InlineData(@"No such directory\" + FileName)]
        public void Unregister_FileOrDirectoryThatDoesNotExist_DoesNothing(string relativePath)
        {
            var filePath = _directory.Combine(relativePath);

            ExternalToolRegistration.Unregister(filePath);

            Assert.Empty(Directory.GetFileSystemEntries(_directory.Path));
        }

        private static XElement RegisterAndRead(string filePath)
        {
            ExternalToolRegistration.Register(filePath, ExecutablePath);

            return JsonTree.Parse(File.ReadAllBytes(filePath));
        }
    }
}

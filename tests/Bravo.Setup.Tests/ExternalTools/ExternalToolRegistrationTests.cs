using System;
using System.IO;
using System.Text;
using System.Xml.Linq;
using Bravo.Setup.ExternalTools;
using Xunit;

namespace Bravo.Setup.Tests.ExternalTools
{
    public sealed class ExternalToolRegistrationTests : IDisposable
    {
        private const string Executable = @"C:\Program Files\SQLBI\Bravo\Bravo.exe";
        private const string ToolFileName = "bravo.pbitool.json";
        private const string IconDataPrefix = "image/png;base64,";

        private readonly TemporaryFolder _folder = new TemporaryFolder();

        public void Dispose()
        {
            _folder.Dispose();
        }

        [Fact]
        public void Register_WritesTheToolAsPowerBIDesktopReadsIt()
        {
            var tool = RegisterAndRead(_folder.Combine(ToolFileName));

            Assert.Equal("Bravo", JsonTree.ReadString(tool, "name"));
            Assert.Equal(Executable, JsonTree.ReadString(tool, "path"));
            Assert.Equal("--server=\"%server%\" --database=\"%database%\"", JsonTree.ReadString(tool, "arguments"));
        }

        [Fact]
        public void Register_WritesADescriptionAndTheVersionOfTheFormat()
        {
            var tool = RegisterAndRead(_folder.Combine(ToolFileName));

            Assert.Equal("1.0", JsonTree.ReadString(tool, "version"));
            Assert.Equal("Bravo for Power BI", JsonTree.ReadString(tool, "description"));
        }

        // The icon is the image that 1.0.x registers, with the media type prefix of the 1.0.x registration.
        [Fact]
        public void Register_WritesTheIconAsADataUriWithoutItsPrefix()
        {
            var tool = RegisterAndRead(_folder.Combine(ToolFileName));

            var iconData = JsonTree.ReadString(tool, "iconData");
            Assert.StartsWith(IconDataPrefix, iconData, StringComparison.Ordinal);
            Assert.Equal(51262, Convert.FromBase64String(iconData.Substring(IconDataPrefix.Length)).Length);
        }

        // People read the file too: quotation marks and backslashes are escaped with a backslash, non-ASCII letters
        // are written unescaped, and the file has no byte order mark.
        [Fact]
        public void Register_AnExecutableWithLettersOfAnotherAlphabet_WritesThemAsTheyAre()
        {
            var toolFile = _folder.Combine(ToolFileName);

            ExternalToolRegistration.Register(toolFile, @"D:\Programmi\Società\Bravo.exe");

            var text = File.ReadAllText(toolFile, Encoding.UTF8);
            Assert.Contains(@"""path"": ""D:\\Programmi\\Società\\Bravo.exe""", text, StringComparison.Ordinal);
            Assert.Contains(@"""arguments"": ""--server=\""%server%\"" --database=\""%database%\""""", text, StringComparison.Ordinal);
            Assert.Equal((byte)'{', File.ReadAllBytes(toolFile)[0]);
        }

        [Fact]
        public void Register_AFolderThatDoesNotExist_CreatesIt()
        {
            var toolFile = _folder.Combine("Microsoft Shared", "Power BI Desktop", "External Tools", ToolFileName);

            ExternalToolRegistration.Register(toolFile, Executable);

            Assert.True(File.Exists(toolFile));
        }

        [Fact]
        public void Register_AFileThatIsAlreadyThere_ReplacesItAndLeavesNoOtherFile()
        {
            var toolFile = _folder.Combine(ToolFileName);
            File.WriteAllText(toolFile, @"{ ""name"": ""Bravo"", ""path"": ""C:\\Old\\Bravo.exe"" }");

            var tool = RegisterAndRead(toolFile);

            Assert.Equal(Executable, JsonTree.ReadString(tool, "path"));
            Assert.Equal(new[] { toolFile }, Directory.GetFiles(_folder.Path));
        }

        private static XElement RegisterAndRead(string toolFile)
        {
            ExternalToolRegistration.Register(toolFile, Executable);

            return JsonTree.Parse(File.ReadAllBytes(toolFile));
        }

        [Fact]
        public void Unregister_RemovesTheFileAndLeavesTheToolsOfOthers()
        {
            var toolFile = _folder.Combine(ToolFileName);
            var otherToolFile = _folder.Combine("other.pbitool.json");
            ExternalToolRegistration.Register(toolFile, Executable);
            File.WriteAllText(otherToolFile, "{}");

            ExternalToolRegistration.Unregister(toolFile);

            Assert.Equal(new[] { otherToolFile }, Directory.GetFiles(_folder.Path));
        }

        [Theory]
        [InlineData(ToolFileName)]
        [InlineData(@"No such folder\" + ToolFileName)]
        public void Unregister_AFileThatIsNotThere_DoesNothing(string relativePath)
        {
            var toolFile = _folder.Combine(relativePath);

            ExternalToolRegistration.Unregister(toolFile);

            Assert.Empty(Directory.GetFileSystemEntries(_folder.Path));
        }
    }
}

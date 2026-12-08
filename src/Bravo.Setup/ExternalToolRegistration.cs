using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace Bravo.Setup
{
    /// <summary>
    /// Registers the application as a Power BI Desktop external tool with a <c>*.pbitool.json</c> file. Power BI
    /// Desktop loads the registration files when it starts and shows a button for each tool on its External Tools
    /// ribbon (https://learn.microsoft.com/power-bi/transform-model/desktop-external-tools-register).
    /// </summary>
    internal static class ExternalToolRegistration
    {
        private const string IconResourceName = "Bravo.Setup.ExternalToolIcon.ico";

        // The icon is an ICO file, but every released version registers it with this media type.
        private const string IconDataPrefix = "image/png;base64,";

        /// <summary>
        /// Writes the registration file, and creates its directory if it doesn't exist. An existing file is
        /// replaced.
        /// </summary>
        public static void Register(string filePath, string executablePath)
        {
            // Installed versions register the tool with the same name and arguments, and the application parses the
            // arguments. ExternalToolRegistrationTests fails if one of them changes.
            var tool = new ExternalTool
            {
                Version = "1.0",
                Name = "Bravo",
                Description = "Bravo for Power BI",
                ExecutablePath = executablePath,
                Arguments = "--server=\"%server%\" --database=\"%database%\"",
                IconData = IconDataPrefix + Convert.ToBase64String(ReadIcon()),
            };

            Directory.CreateDirectory(Path.GetDirectoryName(filePath));

            // The file is indented, and UTF-8 without a byte order mark.
            using (var stream = File.Create(filePath))
            using (var writer = JsonReaderWriterFactory.CreateJsonWriter(stream, Encoding.UTF8, ownsStream: false, indent: true))
            {
                new DataContractJsonSerializer(typeof(ExternalTool)).WriteObject(writer, tool);
            }
        }

        /// <summary>
        /// Deletes the registration file, if it exists. The directory is kept, because other tools register in it.
        /// </summary>
        public static void Unregister(string filePath)
        {
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }
        }

        private static byte[] ReadIcon()
        {
            using (var resource = typeof(ExternalToolRegistration).Assembly.GetManifestResourceStream(IconResourceName))
            {
                if (resource == null)
                {
                    throw new InvalidOperationException($"The assembly has no resource named {IconResourceName}.");
                }

                using (var icon = new MemoryStream())
                {
                    resource.CopyTo(icon);
                    return icon.ToArray();
                }
            }
        }

        /// <summary>
        /// Represents the registration file, with its members in the order of the example in the Power BI Desktop
        /// documentation.
        /// </summary>
        [DataContract]
        private sealed class ExternalTool
        {
            [DataMember(Name = "version", Order = 0)]
            public string Version { get; set; }

            [DataMember(Name = "name", Order = 1)]
            public string Name { get; set; }

            [DataMember(Name = "description", Order = 2)]
            public string Description { get; set; }

            [DataMember(Name = "path", Order = 3)]
            public string ExecutablePath { get; set; }

            [DataMember(Name = "arguments", Order = 4)]
            public string Arguments { get; set; }

            [DataMember(Name = "iconData", Order = 5)]
            public string IconData { get; set; }
        }
    }
}

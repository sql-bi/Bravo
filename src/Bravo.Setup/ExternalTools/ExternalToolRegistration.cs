using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace Bravo.Setup.ExternalTools
{
    /// <summary>
    /// The registration of the application as an external tool of Power BI Desktop: a file that names the
    /// executable to start, in the folder that Power BI Desktop reads when it starts. It is written as Power BI
    /// Desktop documents it, with the name, the arguments and the icon that 1.0.x registers. The caller says where
    /// the file is.
    /// </summary>
    internal static class ExternalToolRegistration
    {
        private const string IconResourceName = "Bravo.Setup.ExternalToolIcon.ico";

        // The media type that 1.0.x registers the same image with.
        private const string IconDataPrefix = "image/png;base64,";

        /// <summary>
        /// Writes the registration file, with its folder when it is missing. A file that is already there is
        /// replaced.
        /// </summary>
        public static void Register(string toolFile, string executable)
        {
            var tool = new ExternalTool
            {
                Version = "1.0",
                Name = "Bravo",
                Description = "Bravo for Power BI",
                ExecutablePath = executable,
                Arguments = "--server=\"%server%\" --database=\"%database%\"",
                IconData = IconDataPrefix + Convert.ToBase64String(ReadIcon()),
            };

            Directory.CreateDirectory(Path.GetDirectoryName(toolFile));

            // Indented UTF-8 with no byte order mark: people read the file too.
            using (var stream = new FileStream(toolFile, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var writer = JsonReaderWriterFactory.CreateJsonWriter(stream, Encoding.UTF8, ownsStream: false, indent: true))
            {
                new DataContractJsonSerializer(typeof(ExternalTool)).WriteObject(writer, tool);
            }
        }

        /// <summary>
        /// Removes the registration file. A file that is not there is not an error. The folder stays: other tools
        /// register in it.
        /// </summary>
        public static void Unregister(string toolFile)
        {
            if (File.Exists(toolFile))
            {
                File.Delete(toolFile);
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

        // The members of the file, in the order of the documentation of Power BI Desktop.
        [DataContract]
        private sealed class ExternalTool
        {
            [DataMember(Name = "version", Order = 0)]
            public string Version { get; set; }

            // In the ribbon of Power BI Desktop: the caption of the button, and its tooltip.
            [DataMember(Name = "name", Order = 1)]
            public string Name { get; set; }

            [DataMember(Name = "description", Order = 2)]
            public string Description { get; set; }

            [DataMember(Name = "path", Order = 3)]
            public string ExecutablePath { get; set; }

            // What Power BI Desktop starts the executable with: the server and the database of the open report.
            [DataMember(Name = "arguments", Order = 4)]
            public string Arguments { get; set; }

            [DataMember(Name = "iconData", Order = 5)]
            public string IconData { get; set; }
        }
    }
}

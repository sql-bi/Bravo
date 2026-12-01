using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace Bravo.Setup.ExternalTools
{
    /// <summary>
    /// The Power BI Desktop external tool registration of Bravo: a <c>*.pbitool.json</c> file, which Power BI
    /// Desktop loads at startup to show a button for the tool in its External Tools ribbon
    /// (https://learn.microsoft.com/power-bi/transform-model/desktop-external-tools-register). The caller passes
    /// the path of the file.
    /// </summary>
    internal static class ExternalToolRegistration
    {
        private const string IconResourceName = "Bravo.Setup.ExternalToolIcon.ico";

        // The embedded image is an ICO file, the same that 1.0.x registers. The media type is "image/png"
        // because the 1.0.x registration has this prefix.
        private const string IconDataPrefix = "image/png;base64,";

        /// <summary>
        /// Writes the registration file, and creates its folder if it does not exist. An existing file is
        /// overwritten.
        /// </summary>
        public static void Register(string toolFile, string executable)
        {
            // Name, Arguments and IconData have the values of the 1.0.x registration.
            // ExternalToolRegistrationTests pins the name and the arguments.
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

            // DataContractJsonSerializer is part of .NET Framework, so the library needs no JSON package. The
            // file is indented, and UTF-8 without a byte order mark.
            using (var stream = new FileStream(toolFile, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var writer = JsonReaderWriterFactory.CreateJsonWriter(stream, Encoding.UTF8, ownsStream: false, indent: true))
            {
                new DataContractJsonSerializer(typeof(ExternalTool)).WriteObject(writer, tool);
            }
        }

        /// <summary>
        /// Deletes the registration file, if it exists. The folder is kept, because other tools register in it.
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

        // The JSON members, in the order of the example in the Power BI Desktop documentation.
        [DataContract]
        private sealed class ExternalTool
        {
            [DataMember(Name = "version", Order = 0)]
            public string Version { get; set; }

            // Power BI Desktop shows "name" as the caption of the button, and "description" as its tooltip.
            [DataMember(Name = "name", Order = 1)]
            public string Name { get; set; }

            [DataMember(Name = "description", Order = 2)]
            public string Description { get; set; }

            [DataMember(Name = "path", Order = 3)]
            public string ExecutablePath { get; set; }

            // The command-line arguments of the executable. Power BI Desktop replaces %server% with the server
            // name and port of its local Analysis Services instance, and %database% with the database name of
            // the model.
            [DataMember(Name = "arguments", Order = 4)]
            public string Arguments { get; set; }

            [DataMember(Name = "iconData", Order = 5)]
            public string IconData { get; set; }
        }
    }
}

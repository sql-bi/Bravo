using System.Runtime.Serialization.Json;
using System.Xml;
using System.Xml.Linq;

namespace Bravo.Setup.Tests
{
    /// <summary>
    /// Reads a JSON object with the reader of .NET Framework, which sees a document as XML: the root element is
    /// the object, each element in it a member, and the attribute <c>type</c> of an element says what its value is.
    /// </summary>
    internal static class JsonTree
    {
        public static XElement Parse(byte[] json)
        {
            using (var reader = JsonReaderWriterFactory.CreateJsonReader(json, XmlDictionaryReaderQuotas.Max))
            {
                return XElement.Load(reader);
            }
        }

        /// <summary>
        /// The value of a member of type string at the end of a path of members, or <see langword="null"/> when it
        /// is missing or of another type.
        /// </summary>
        public static string ReadString(XElement value, params string[] path)
        {
            var member = value;
            foreach (var name in path)
            {
                member = member?.Element(name);
            }

            return (string)member?.Attribute("type") == "string" ? member.Value : null;
        }
    }
}

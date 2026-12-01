using System.Runtime.Serialization.Json;
using System.Xml;
using System.Xml.Linq;

namespace Bravo.Setup.Tests
{
    /// <summary>
    /// Reads a JSON object with <see cref="JsonReaderWriterFactory"/>, the JSON reader of .NET Framework, which
    /// exposes a JSON document as XML: the root element is the object, each child element is a member, and the
    /// <c>type</c> attribute of an element is the JSON type of its value.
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
        /// Returns the value of the string member at the end of a path of member names, or <see langword="null"/>
        /// if the member is missing or is not a string.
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

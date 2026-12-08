using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Xml;
using System.Xml.Linq;

namespace Bravo.Setup.Tests
{
    /// <summary>
    /// Reads a JSON object with <see cref="JsonReaderWriterFactory"/>, the JSON reader in .NET Framework, which
    /// exposes a JSON document as XML. The root element is the object, each child element is a member, and the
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
        /// Gets the value of the string member at the end of a path of member names, or <see langword="null"/> if
        /// the member is missing or isn't a string.
        /// </summary>
        public static string ReadString(XElement value, params string[] path)
        {
            var member = Find(value, path);

            return (string)member?.Attribute("type") == "string" ? member.Value : null;
        }

        /// <summary>
        /// Gets the string members of the object at the end of a path of member names, by name.
        /// </summary>
        public static Dictionary<string, string> ReadStrings(XElement value, params string[] path)
        {
            return Find(value, path).Elements()
                .Where(member => (string)member.Attribute("type") == "string")
                .ToDictionary(member => member.Name.LocalName, member => member.Value);
        }

        private static XElement Find(XElement value, string[] path)
        {
            var member = value;
            foreach (var name in path)
            {
                member = member?.Element(name);
            }

            return member;
        }
    }
}

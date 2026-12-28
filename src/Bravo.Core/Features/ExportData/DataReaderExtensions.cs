using System;
using System.Data;
using System.Linq;

namespace Bravo.Core.Features.ExportData;

internal static class DataReaderExtensions
{
    extension(IDataReader reader)
    {
        /// <summary>
        /// Returns the names of the columns, without the name of their table.
        /// </summary>
        public string[] GetColumnNames(string tableName)
        {
            // The reader returns names such as Sales[Amount]. Both parts can contain brackets, so go by the length of
            // the table's name instead of looking for a bracket.
            var fullNames = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName);

            return [.. fullNames.Select(fullName => fullName[(tableName.Length + 1)..^1])];
        }

        public Type[] GetColumnTypes()
        {
            return [.. Enumerable.Range(0, reader.FieldCount).Select(reader.GetFieldType)];
        }
    }
}

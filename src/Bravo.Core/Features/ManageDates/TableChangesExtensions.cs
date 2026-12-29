using System.Collections.Generic;
using Dax.Template.Model;

namespace Bravo.Core.Features.ManageDates;

internal static class TableChangesExtensions
{
    extension(ModelChanges.TableChanges table)
    {
        /// <summary>
        /// Gets the rows that the library has read, or <see langword="null"/> if the table isn't calculated or none of
        /// its columns change. Each row is a dictionary with the names of the columns as its keys.
        /// </summary>
        public IReadOnlyList<object>? SampleRows => (IReadOnlyList<object>?)table.Preview;
    }
}

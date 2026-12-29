using System.Linq;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Core.Features.ManageDates;

internal static class ModelExtensions
{
    extension(Model model)
    {
        public TableNameStatus CheckTableName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Any(char.IsControl))
            {
                return TableNameStatus.Invalid;
            }

            if (model.Tables.Find(name) is not { } table)
            {
                return TableNameStatus.Available;
            }

            return table.Partitions.FirstOrDefault()?.SourceType == PartitionSourceType.Calculated
                ? TableNameStatus.Replaceable
                : TableNameStatus.Taken;
        }
    }
}

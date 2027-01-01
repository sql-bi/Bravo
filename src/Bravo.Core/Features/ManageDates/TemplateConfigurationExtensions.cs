using System;
using System.Linq;
using Dax.Template.Interfaces;
using Dax.Template.Measures;
using Dax.Template.Tables;
using Dax.Template.Tables.Dates;

namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Finds the parts of a template. The library identifies each one by the name of a class.
/// </summary>
internal static class TemplateConfigurationExtensions
{
    extension(ITemplates.TemplateEntry entry)
    {
        public bool IsMeasures => entry.Class == nameof(MeasuresTemplate);
    }

    extension(TemplateConfiguration template)
    {
        public ITemplates.TemplateEntry? DatesEntry => template.FindEntry(nameof(CustomDateTable));

        public ITemplates.TemplateEntry? HolidaysEntry => template.FindEntry(nameof(HolidaysTable));

        public ITemplates.TemplateEntry? HolidaysDefinitionEntry => template.FindEntry(nameof(HolidaysDefinitionTable));

        public ITemplates.TemplateEntry? MeasuresEntry => template.FindEntry(nameof(MeasuresTemplate));

        private ITemplates.TemplateEntry? FindEntry(string className)
        {
            var entries = template.Templates?.Where(entry => entry.Class == className).ToArray() ?? [];

            // The library would apply them all, but the page has one set of options for each part.
            return entries.Length > 1
                ? throw new InvalidOperationException($"The template has more than one part of the class {className}.")
                : entries.FirstOrDefault();
        }
    }
}

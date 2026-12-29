using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Bravo.Core.Policies;
using Dax.Template;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Provides the templates that come with Bravo.
/// </summary>
internal sealed class DateTemplates(ApplicationPolicies policies)
{
    private static readonly string s_folder = Path.Combine(AppContext.BaseDirectory, "DateTemplates");

    private readonly ApplicationPolicies _policies = policies;
    private readonly Lazy<DateTemplate[]> _templates = new(LoadTemplates);

    /// <summary>
    /// Returns the template that the options were created from, or <see langword="null"/> if it doesn't come with
    /// Bravo.
    /// </summary>
    public DateTemplate? Find(DateConfiguration configuration)
    {
        if (configuration.IsCustom || configuration.TemplateUri is not { } address)
        {
            return null;
        }

        // Bravo 1.x stores the path on the user's computer. Some users remove the folder, because they keep the model
        // in Git: https://github.com/sql-bi/Bravo/issues/872
        var fileName = address.Split('/', '\\').Last();

        return _templates.Value.FirstOrDefault(template =>
            string.Equals(fileName, template.Id + Package.TEMPLATE_FILE_EXTENSION, StringComparison.OrdinalIgnoreCase));
    }

    public DateTemplate? Find(string? id)
    {
        return _templates.Value.FirstOrDefault(template => template.Id == id);
    }

    /// <summary>
    /// Returns the options that the user can start from: the ones that were last applied to the model, if any, and then
    /// the ones of each template.
    /// </summary>
    public Result<DateConfiguration[]> GetConfigurations(Model model)
    {
        DateConfiguration? current;
        try
        {
            current = DateConfigurationProperty.Read(model);
        }
        catch (JsonException exception)
        {
            return ManageDatesErrors.ConfigurationNotReadable(exception);
        }

        // The policy hides the templates. As in Bravo 1.x, the options of the model still work.
        var templates = _policies.BuiltInTemplatesEnabled is false ? [] : _templates.Value;
        if (current is null)
        {
            return templates.Select(template => template.Configuration).ToArray();
        }

        // The options of the model take the place of the initial ones of their template.
        var currentTemplate = Find(current);
        var otherTemplates = templates.Where(template => template != currentTemplate);

        return otherTemplates.Select(template => template.Configuration).Prepend(current).ToArray();
    }

    private static DateTemplate[] LoadTemplates()
    {
        return
        [
            .. Package.FindTemplateFiles(s_folder)
                .Order(StringComparer.Ordinal)
                .Select(DateTemplate.LoadFromFile),
        ];
    }
}

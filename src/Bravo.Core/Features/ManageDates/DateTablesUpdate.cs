using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using Dax.Template;
using Dax.Template.Constants;
using Dax.Template.Interfaces;
using Dax.Template.Model;
using Dax.Template.Tables;
using Model = Microsoft.AnalysisServices.Tabular.Model;

namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Creates or updates the date tables, the holidays tables and the time intelligence measures of a model.
/// </summary>
internal sealed class DateTablesUpdate(DateTemplate template, DateConfiguration configuration)
{
    private readonly DateConfiguration _configuration = configuration;
    private readonly DateTemplate _template = template;

    /// <summary>
    /// Returns the sample rows of the date table.
    /// </summary>
    public IReadOnlyList<object> GetDateTableRows(ModelChanges changes)
    {
        // A table that already exists keeps its name, which can differ from the chosen one in upper and lower case.
        var dateTable = changes.ModifiedObjects.FirstOrDefault(
            table => table.Name.Equals(_configuration.DateTableName, StringComparison.OrdinalIgnoreCase));

        return dateTable?.SampleRows ?? [];
    }

    /// <summary>
    /// Changes the model and stores the options in it. Returns the stored options.
    /// </summary>
    public Result<DateConfiguration> Apply(Model model, CancellationToken cancellationToken)
    {
        return RunEngine(model, (engine, configuration) =>
        {
            engine.ApplyTemplates(model, cancellationToken);
            DateConfigurationProperty.Write(model, configuration);

            return configuration;
        });
    }

    /// <summary>
    /// Changes the model like <see cref="Apply"/> and returns everything that has changed. With thousands of new
    /// measures this takes minutes, because the library compares each one with all the others.
    /// </summary>
    public Result<ModelChanges> Preview(Model model, CancellationToken cancellationToken)
    {
        return RunEngine(model, (engine, _) =>
        {
            engine.ApplyTemplates(model, cancellationToken);

            return Engine.GetModelChanges(model, cancellationToken);
        });
    }

    /// <summary>
    /// Returns only the changes to the tables. This takes seconds even with thousands of new measures, and still fails
    /// if the library can't create them. Never save the model afterwards: unlike <see cref="Apply"/>, this creates the
    /// existing measures again, so they lose what the library doesn't set, such as their translations.
    /// </summary>
    public Result<ModelChanges> PreviewTables(Model model, CancellationToken cancellationToken)
    {
        return RunEngine(model, (engine, _) =>
        {
            var entries = engine.Configuration.Templates!;
            var tables = entries.Where(entry => !entry.IsMeasures);
            var measures = entries.Where(entry => entry.IsMeasures);

            ApplyEntries(engine, tables, model, cancellationToken);
            var changes = Engine.GetModelChanges(model, cancellationToken);

            // The user has to know at once if the library can't create the measures.
            RemoveMeasures(model, cancellationToken);
            ApplyEntries(engine, measures, model, cancellationToken);

            return changes;
        });
    }

    /// <summary>
    /// Applies some of a template's entries. The library has no method for this: it applies all the entries that its
    /// configuration has at the time.
    /// </summary>
    private static void ApplyEntries(
        Engine engine,
        IEnumerable<ITemplates.TemplateEntry> entries,
        Model model,
        CancellationToken cancellationToken)
    {
        engine.Configuration.Templates = [.. entries];
        engine.ApplyTemplates(model, cancellationToken);
    }

    /// <summary>
    /// Removes the measures that Manage Dates created earlier. Otherwise the library compares each of them with all the
    /// new ones, which takes minutes with thousands of measures and can't be canceled.
    /// </summary>
    private static void RemoveMeasures(Model model, CancellationToken cancellationToken)
    {
        foreach (var table in model.Tables)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var measures = table.Measures
                .Where(measure => measure.Annotations.Contains(Attributes.SQLBI_TEMPLATE_ATTRIBUTE))
                .ToList();
            foreach (var measure in measures)
            {
                table.Measures.Remove(measure);
            }
        }
    }

    /// <summary>
    /// Determines whether the library can use the names of the tables. It creates the tables of the parts that are on,
    /// and deletes the ones that have the names of the parts that are off, so two names can't be the same. The tables
    /// of an existing calendar keep their names, even if the user has called the date table Holidays.
    /// </summary>
    private static bool CanUseTableNames(Model model, TemplateConfiguration template, bool hasCalendar)
    {
        var entries = template.Templates!;
        var newNames = GetTableNames(entries.Where(entry => entry.IsEnabled));
        var names = hasCalendar ? newNames : GetTableNames(entries);

        return names.Distinct(StringComparer.OrdinalIgnoreCase).Count() == names.Count
            && newNames.All(name =>
                model.CheckTableName(name) is TableNameStatus.Available or TableNameStatus.Replaceable);
    }

    private static List<string> GetTableNames(IEnumerable<ITemplates.TemplateEntry> entries)
    {
        return [.. entries.SelectMany(entry => new[] { entry.Table, entry.ReferenceTable }).OfType<string>()];
    }

    private Result<T> RunEngine<T>(Model model, Func<Engine, DateConfiguration, T> run)
        where T : notnull
    {
        try
        {
            var current = DateConfigurationProperty.Read(model);
            // Another template would delete what the custom one has created, and Bravo couldn't bring it back.
            if (current is { IsCustom: true })
            {
                return ManageDatesErrors.TemplateNotAvailable;
            }

            var configuration = current is null ? _configuration : _configuration.WithHiddenOptions(current);
            var engine = _template.CreateEngine(configuration);

            // The page checks the names too, but the user can ask for a preview before it has finished, and the model
            // can change after the preview.
            return CanUseTableNames(model, engine.Configuration, hasCalendar: current is not null)
                ? run(engine, configuration)
                : ManageDatesErrors.TableNameNotAvailable;
        }
        // Somebody can edit the options of the model while the page is open.
        catch (JsonException exception)
        {
            return ManageDatesErrors.ConfigurationNotReadable(exception);
        }
        // The library doesn't document the exceptions that it throws.
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return ManageDatesErrors.TemplateFailed(exception);
        }
    }
}

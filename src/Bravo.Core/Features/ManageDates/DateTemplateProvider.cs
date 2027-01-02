using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Policies;
using Bravo.Core.Settings;
using Bravo.Core.Threading;
using Dax.Template;

namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Provides all the templates of Manage Dates: the ones that come with Bravo, the organization's and the user's. The
/// page knows only their IDs, so it can't make Bravo read another file.
/// </summary>
internal sealed class DateTemplateProvider(
    ApplicationPolicies policies,
    CustomDateTemplateReader customTemplateReader,
    UserSettingsFile settingsFile)
{
    private static readonly string s_folder = Path.Combine(AppContext.BaseDirectory, "DateTemplates");

    private readonly Lazy<DateTemplate[]> _builtInTemplates = new(LoadBuiltInTemplates);
    private readonly CustomDateTemplateReader _customTemplateReader = customTemplateReader;
    // The custom templates that the page knows, by ID.
    private readonly ConcurrentDictionary<string, DateConfiguration> _knownTemplates = new();
    private readonly ApplicationPolicies _policies = policies;
    private readonly UserSettingsFile _settingsFile = settingsFile;

    /// <summary>
    /// Gets the templates that come with Bravo, or an empty list if the policy hides them.
    /// </summary>
    public IReadOnlyList<DateTemplate> BuiltInTemplates =>
        _policies.BuiltInTemplatesEnabled is false ? [] : _builtInTemplates.Value;

    private bool CanUseUserTemplates =>
        _policies.CustomTemplatesEnabled ?? _settingsFile.Read().Settings.CustomTemplatesEnabled;

    /// <summary>
    /// Returns the template with the given ID, or an error if its file can't be found or read. This can take as long
    /// as Windows waits for a server.
    /// </summary>
    public async Task<Result<DateTemplate>> FindAsync(string? id, CancellationToken cancellationToken)
    {
        if (_builtInTemplates.Value.FirstOrDefault(template => template.Id == id) is { } builtInTemplate)
        {
            return builtInTemplate;
        }

        return id is not null && _knownTemplates.TryGetValue(id, out var configuration)
            ? await LoadAsync(configuration, cancellationToken)
            : ManageDatesErrors.TemplateNotFound(name: null);
    }

    /// <summary>
    /// Returns the templates that the user can choose for a report. Leaves out the custom ones that Bravo can't read,
    /// or not within the given time.
    /// </summary>
    /// <param name="current">The options that the report stores, if any.</param>
    /// <param name="timeout">How long to wait for files that may be on the network.</param>
    public async Task<DateTemplateChoices> GetChoicesAsync(
        DateConfiguration? current,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var reading = _customTemplateReader.ReadAsync(timeout, cancellationToken);
        var findingFile = current is { IsCustom: true } ? FileExistsAsync(current.TemplatePath) : Task.FromResult(true);
        var isFileChecked = await findingFile.TryWaitAsync(timeout, cancellationToken);
        var hasFile = isFileChecked && await findingFile;
        var customTemplates = await reading;

        var choices = GetAllChoices(current, hasFile, customTemplates);
        foreach (var choice in choices.Where(choice => choice.Configuration.IsCustom))
        {
            _knownTemplates[choice.TemplateId!] = choice.Configuration;
        }

        return new DateTemplateChoices(
            choices,
            isFileChecked && customTemplates.IsComplete,
            customTemplates.OrganizationError);
    }

    /// <summary>
    /// Returns a custom template that the user has just picked. It isn't added to the user's list.
    /// </summary>
    public async Task<Result<DateTemplateChoice>> OpenAsync(string path, CancellationToken cancellationToken)
    {
        var template = await Task.RunBlocking(() => DateTemplate.LoadPackage(path)).WaitAsync(cancellationToken);
        if (!template.IsSuccess)
        {
            return template.Error;
        }

        _knownTemplates[template.Value.Id] = template.Value.Configuration;

        return new DateTemplateChoice(template.Value);
    }

    private static DateTemplate[] LoadBuiltInTemplates()
    {
        return
        [
            .. Package.FindTemplateFiles(s_folder)
                .Order(StringComparer.Ordinal)
                .Select(DateTemplate.LoadBuiltIn),
        ];
    }

    private static Task<bool> FileExistsAsync(string? path)
    {
        return path is null ? Task.FromResult(false) : Task.RunBlocking(() => File.Exists(path));
    }

    /// <summary>
    /// Returns the ID that the custom template of a report has in the lists. If its file isn't there, or Windows is
    /// still looking for it, the template with its name takes its place.
    /// </summary>
    private static string? FindListedId(
        DateConfiguration configuration,
        bool hasFile,
        CustomDateTemplateList customTemplates)
    {
        if (hasFile)
        {
            return DateTemplate.CreateId(configuration.TemplatePath!);
        }

        var template = customTemplates.FindByName(configuration.Name);

        return template is { IsSuccess: true } ? template.Value.Id : null;
    }

    private DateTemplateChoice[] GetAllChoices(
        DateConfiguration? current,
        bool hasFile,
        CustomDateTemplateList customTemplates)
    {
        var choices = new List<DateTemplateChoice>();
        if (current is not null)
        {
            choices.Add(new DateTemplateChoice(current, GetId(current)));
        }

        // The policy can hide these templates. As in Bravo 1.x, a report that already uses one keeps its options.
        choices.AddRange(BuiltInTemplates.Select(template => new DateTemplateChoice(template)));

        // The options of the report are already the first choice, so don't list its template too.
        var currentId = current is { IsCustom: true } ? FindListedId(current, hasFile, customTemplates) : null;
        var canUseUserTemplates = CanUseUserTemplates;
        foreach (var template in customTemplates.Templates)
        {
            var canUse = canUseUserTemplates || template.Type == DateTemplateType.Organization;
            if (canUse && template.Template is { IsSuccess: true } && template.Template.Value.Id != currentId)
            {
                choices.Add(new DateTemplateChoice(template.Template.Value, template.Type));
            }
        }

        return [.. choices.DistinctBy(choice => choice.TemplateId)];
    }

    /// <summary>
    /// Returns the ID of the template that the options of a report were created from, or <see langword="null"/> if it's
    /// a template of Bravo's that this version doesn't have.
    /// </summary>
    private string? GetId(DateConfiguration configuration)
    {
        if (configuration.IsCustom)
        {
            // If the author has renamed the template, two reports can have the same path and different names. The name
            // matters when the file isn't there.
            return DateTemplate.CreateId(
                $"{configuration.TemplatePath ?? configuration.TemplateUri}|{configuration.Name}");
        }

        // Bravo 1.x stores the path on the user's computer. Some users remove the folder, because they keep the model
        // in Git: https://github.com/sql-bi/Bravo/issues/872
        var fileName = configuration.TemplateUri?.Split('/', '\\').Last();

        return _builtInTemplates.Value
            .FirstOrDefault(template => string.Equals(
                fileName,
                template.Id + Package.TEMPLATE_FILE_EXTENSION,
                StringComparison.OrdinalIgnoreCase))
            ?.Id;
    }

    /// <summary>
    /// Loads a custom template from its path or, if the file has moved, finds the one with its name in the lists.
    /// </summary>
    private async Task<Result<DateTemplate>> LoadAsync(
        DateConfiguration configuration,
        CancellationToken cancellationToken)
    {
        var path = configuration.TemplatePath;
        if (await FileExistsAsync(path).WaitAsync(cancellationToken))
        {
            return await Task.RunBlocking(() => DateTemplate.LoadPackage(path!)).WaitAsync(cancellationToken);
        }

        var template = await _customTemplateReader.FindByNameAsync(configuration.Name, cancellationToken);

        // As in Bravo 1.x, the report keeps the address that it has, which still works for the author of the report.
        return template.IsSuccess ? template.Value.WithAddress(configuration.TemplateUri) : template;
    }
}

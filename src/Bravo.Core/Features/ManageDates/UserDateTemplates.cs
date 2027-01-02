using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Bravo.Core.Json;
using Bravo.Core.Settings;

namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Reads and changes the user's list of date templates, which is part of the settings file. Only the user removes
/// templates from the list. It keeps the ones whose files are gone or damaged, and even the entries that Bravo can't
/// read.
/// </summary>
internal sealed class UserDateTemplates(UserSettingsFile settingsFile)
{
    private static readonly JsonSerializerOptions s_serializerOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly UserSettingsFile _settingsFile = settingsFile;

    /// <summary>
    /// Returns the entries in the order in which the user added them.
    /// </summary>
    public IReadOnlyList<UserDateTemplateEntry> Read()
    {
        var templates = CopyEntries(_settingsFile.Read().Settings.DateTemplates);

        return [.. templates.Select(Parse).OfType<UserDateTemplateEntry>().DistinctBy(entry => entry.Id)];
    }

    public UserDateTemplateEntry? Find(string id)
    {
        return Read().FirstOrDefault(entry => entry.Id == id);
    }

    /// <summary>
    /// Adds a template to the end of the list, or replaces the entry for the same one. An entry that has only a
    /// workspace never replaces another, which may have a package.
    /// </summary>
    public Result Add(UserDateTemplateEntry entry)
    {
        return _settingsFile.Update(settings =>
        {
            var templates = CopyEntries(settings.DateTemplates);
            var index = templates.ToList().FindIndex(node => Parse(node)?.HasSameTemplate(entry) is true);
            if (index >= 0 && entry.Path is null)
            {
                return settings;
            }

            var newNode = JsonSerializer.SerializeToNode(entry, s_serializerOptions);
            if (index >= 0)
            {
                templates[index] = newNode;
            }
            else
            {
                templates.Add(newNode);
            }

            return settings.WithDateTemplates(templates);
        });
    }

    /// <summary>
    /// Removes a template from the list. Its files stay.
    /// </summary>
    public Result Remove(string id)
    {
        return _settingsFile.Update(settings =>
        {
            var templates = CopyEntries(settings.DateTemplates);
            templates.RemoveAll(node => Parse(node)?.Id == id);

            return settings.WithDateTemplates(templates);
        });
    }

    private static UserDateTemplateEntry? Parse(JsonNode? node)
    {
        return node is JsonObject members
            ? LenientJsonDeserializer.Deserialize<UserDateTemplateEntry>(members, s_serializerOptions).Value
            : null;
    }

    private static JsonArray CopyEntries(JsonNode? templates)
    {
        return templates?.DeepClone() as JsonArray ?? [];
    }
}

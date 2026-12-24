using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Bravo.Core.Json;

namespace Bravo.Core.Settings;

internal static class UserSettingsErrors
{
    /// <summary>
    /// The settings file isn't a JSON object, so all settings have their default values.
    /// </summary>
    public static Error InvalidFile(JsonException exception)
    {
        return new("settings/invalid-file", "The settings file isn't valid.", exception);
    }

    /// <summary>
    /// Some values in the settings file are invalid, so those settings have their default values.
    /// </summary>
    public static Error InvalidValues(IReadOnlyList<JsonMemberError> errors)
    {
        var names = string.Join(", ", errors.Select(error => error.Name));
        var causes = new AggregateException(errors.Select(error => error.Exception));
        var exception = new JsonException($"These settings aren't valid: {names}.", causes);

        return new("settings/invalid-values", "Some settings aren't valid.", exception);
    }

    /// <summary>
    /// The settings file can't be opened. Its content may be valid, so don't overwrite it.
    /// </summary>
    public static Error ReadFailed(Exception exception)
    {
        return new("settings/read-failed", "The settings file can't be opened.", exception);
    }

    public static Error SaveFailed(Exception exception)
    {
        return new("settings/save-failed", "The settings file can't be saved.", exception);
    }
}

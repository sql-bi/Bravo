using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Bravo.Core.Json;

namespace Bravo.Core.Settings;

internal static class UserSettingsErrors
{
    public const string ReadFailedCode = "settings/read-failed";

    public static Error InvalidFile(JsonException exception)
    {
        return new("settings/invalid-file", "The settings file isn't valid.", exception);
    }

    public static Error InvalidValues(IReadOnlyList<JsonMemberError> errors)
    {
        var names = string.Join(", ", errors.Select(error => error.Name));
        var causes = new AggregateException(errors.Select(error => error.Exception));
        var exception = new JsonException($"These settings aren't valid: {names}.", causes);

        return new("settings/invalid-values", "Some settings aren't valid.", exception);
    }

    /// <summary>
    /// Returns the error for a settings file that can't be read. Don't overwrite the file, because its content may be
    /// valid.
    /// </summary>
    public static Error ReadFailed(Exception exception)
    {
        return new(ReadFailedCode, "The settings file can't be opened.", exception);
    }

    public static Error SaveFailed(Exception exception)
    {
        return new("settings/save-failed", "The settings file can't be saved.", exception);
    }
}

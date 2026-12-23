using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Bravo.Core.Json;

namespace Bravo.Core.Settings;

internal sealed class UserSettingsException : Exception
{
    private UserSettingsException(UserSettingsError error, string message, Exception innerException)
        : base(message, innerException)
    {
        Error = error;
    }

    public UserSettingsError Error { get; }

    public static UserSettingsException InvalidFile(JsonException innerException)
    {
        return new(UserSettingsError.InvalidFile, "The settings file isn't valid.", innerException);
    }

    public static UserSettingsException InvalidValues(IReadOnlyList<JsonMemberError> errors)
    {
        var names = string.Join(", ", errors.Select(error => error.Name));
        var innerException = new AggregateException(errors.Select(error => error.Exception));

        return new(UserSettingsError.InvalidValues, $"These settings aren't valid: {names}.", innerException);
    }

    public static UserSettingsException ReadFailed(Exception innerException)
    {
        return new(UserSettingsError.ReadFailed, "The settings file can't be opened.", innerException);
    }

    public static UserSettingsException SaveFailed(Exception innerException)
    {
        return new(UserSettingsError.SaveFailed, "The settings file can't be saved.", innerException);
    }
}

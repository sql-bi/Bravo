using System.Diagnostics;
using Bravo.Core.Settings;
using Bravo.Host.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Bravo.Host.Settings;

internal static class UserSettingsProblem
{
    private const string InvalidFileType = "https://docs.sqlbi.com/bravo/problems/settings/invalid-file";
    private const string InvalidValuesType = "https://docs.sqlbi.com/bravo/problems/settings/invalid-values";
    private const string ReadFailedType = "https://docs.sqlbi.com/bravo/problems/settings/read-failed";
    private const string SaveFailedType = "https://docs.sqlbi.com/bravo/problems/settings/save-failed";

    public static ProblemDetails Create(UserSettingsException exception)
    {
        var (type, title) = GetProblemType(exception.Error);

        return exception.ToProblemDetails(type, title);
    }

    private static (string Type, string Title) GetProblemType(UserSettingsError error)
    {
        return error switch
        {
            UserSettingsError.InvalidFile => (InvalidFileType, "The settings file isn't valid."),
            UserSettingsError.InvalidValues => (InvalidValuesType, "Some settings aren't valid."),
            UserSettingsError.ReadFailed => (ReadFailedType, "The settings file can't be opened."),
            UserSettingsError.SaveFailed => (SaveFailedType, "The settings file can't be saved."),
            _ => throw new UnreachableException(),
        };
    }
}

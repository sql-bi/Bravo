using System;

namespace Bravo.Core.Features.ManageDates;

internal static class ManageDatesErrors
{
    /// <summary>
    /// Gets the error for tables that Manage Dates can't create because of their names.
    /// </summary>
    public static Error TableNameNotAvailable { get; } =
        new("manage-dates/table-name-not-available", "Bravo can't create tables with the chosen names.");

    /// <summary>
    /// Gets the error for a template that a user or an organization made.
    /// </summary>
    public static Error TemplateNotAvailable { get; } =
        new("manage-dates/template-not-available", "Bravo doesn't support custom templates yet.");

    /// <summary>
    /// Creates the error for a model whose stored options aren't valid, for example because somebody edited them.
    /// </summary>
    public static Error ConfigurationNotReadable(Exception exception)
    {
        return new(
            "manage-dates/configuration-not-readable",
            "Bravo can't read the Manage Dates options that the model stores.",
            exception);
    }

    public static Error TemplateFailed(Exception exception)
    {
        return new("manage-dates/template-failed", "Bravo can't apply the date template.", exception);
    }
}

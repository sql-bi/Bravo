using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Dax.Template.Constants;
using Microsoft.AnalysisServices.Tabular;
using JsonSerializer = System.Text.Json.JsonSerializer;

namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Reads and writes the extended property in which a model stores the options that were last applied to it. Bravo 1.x
/// uses the same property, so never change its name or its format.
/// </summary>
internal static class DateConfigurationProperty
{
    private const string Name = "SQLBI_BRAVO_ManageDatesConfiguration";

    private static readonly JsonSerializerOptions s_serializerOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>
    /// Returns the options that were last applied to a model, with the current names of the tables, or
    /// <see langword="null"/> if there are none or the user has deleted the tables.
    /// </summary>
    /// <exception cref="JsonException">The options aren't valid.</exception>
    public static DateConfiguration? Read(Model model)
    {
        if (model.ExtendedProperties.Find(Name) is not JsonExtendedProperty property)
        {
            return null;
        }

        var configuration = JsonSerializer.Deserialize<DateConfiguration>(property.Value, s_serializerOptions);
        if (configuration is null || !HasTables(model, configuration))
        {
            return null;
        }

        return RemoveUnknownValues(UpdateTableNames(model, configuration)) with
        {
            IsCurrent = true,
        };
    }

    /// <summary>
    /// Stores the options that were applied to a model, in place of the earlier ones.
    /// </summary>
    public static void Write(Model model, DateConfiguration configuration)
    {
        var value = JsonSerializer.Serialize(configuration, s_serializerOptions);
        if (model.ExtendedProperties.Find(Name) is JsonExtendedProperty property)
        {
            property.Value = value;
        }
        else
        {
            model.ExtendedProperties.Add(new JsonExtendedProperty
            {
                Name = Name,
                Value = value,
            });
        }
    }

    /// <summary>
    /// Removes the values that Bravo doesn't know, such as the quarter pattern of a custom template. Without a value,
    /// the template's own applies.
    /// </summary>
    private static DateConfiguration RemoveUnknownValues(DateConfiguration configuration)
    {
        var defaults = configuration.Defaults ?? new DateDefaults();

        return configuration with
        {
            AutoNaming = GetKnownValue(configuration.AutoNaming),
            Defaults = defaults with
            {
                FirstDayOfWeek = GetKnownValue(defaults.FirstDayOfWeek),
                TypeStartFiscalYear = GetKnownValue(defaults.TypeStartFiscalYear),
                QuarterWeekType = GetKnownValue(defaults.QuarterWeekType),
                WeeklyType = GetKnownValue(defaults.WeeklyType),
            },
        };
    }

    private static TEnum? GetKnownValue<TEnum>(TEnum? value)
        where TEnum : struct, Enum
    {
        return value is { } number && Enum.IsDefined(number) ? number : null;
    }

    private static bool HasTables(Model model, DateConfiguration configuration)
    {
        string[] templates = configuration.HasHolidays
            ? [Attributes.SQLBI_TEMPLATE_DATES, Attributes.SQLBI_TEMPLATE_HOLIDAYS]
            : [Attributes.SQLBI_TEMPLATE_DATES];

        return model.Tables.Any(table => templates.Contains(GetAnnotation(table, Attributes.SQLBI_TEMPLATE_ATTRIBUTE)));
    }

    private static DateConfiguration UpdateTableNames(Model model, DateConfiguration configuration)
    {
        const string Dates = Attributes.SQLBI_TEMPLATE_DATES;
        const string Holidays = Attributes.SQLBI_TEMPLATE_HOLIDAYS;

        var updatedConfiguration = configuration with
        {
            DateTableName = FindTableName(model, Dates, Attributes.SQLBI_TEMPLATETABLE_DATE)
                ?? configuration.DateTableName,
            DateReferenceTableName = FindTableName(model, Dates, Attributes.SQLBI_TEMPLATETABLE_DATEAUTOTEMPLATE)
                ?? configuration.DateReferenceTableName,
        };
        if (!configuration.HasHolidays)
        {
            return updatedConfiguration;
        }

        return updatedConfiguration with
        {
            HolidaysTableName = FindTableName(model, Holidays, Attributes.SQLBI_TEMPLATETABLE_HOLIDAYS)
                ?? configuration.HolidaysTableName,
            HolidaysDefinitionTableName =
                FindTableName(model, Holidays, Attributes.SQLBI_TEMPLATETABLE_HOLIDAYSDEFINITION)
                ?? configuration.HolidaysDefinitionTableName,
        };
    }

    /// <summary>
    /// Returns the name of the table that Manage Dates created with these annotations, or <see langword="null"/> if
    /// there isn't exactly one.
    /// </summary>
    private static string? FindTableName(Model model, string template, string templateTable)
    {
        var tables = model.Tables
            .Where(table => GetAnnotation(table, Attributes.SQLBI_TEMPLATE_ATTRIBUTE) == template)
            .Where(table => GetAnnotation(table, Attributes.SQLBI_TEMPLATETABLE_ATTRIBUTE) == templateTable)
            .ToList();

        return tables.Count == 1 ? tables[0].Name : null;
    }

    private static string? GetAnnotation(Table table, string name)
    {
        return table.Annotations.Find(name)?.Value;
    }
}

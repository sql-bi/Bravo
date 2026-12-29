using System.Text.Json.Nodes;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Tests.Shared;

/// <summary>
/// A model to which Bravo 1.0.14 has applied the Weekly template with holidays.
/// </summary>
internal static class SampleDateModel
{
    public const string TemplateUri =
        "file:///C:/Users/user/AppData/Local/Bravo/.temp/ManageDates/Templates/Config-07.template.json";

    // Bravo 1.x reads and writes this property, so the tests don't take its name or its format from the code.
    private const string PropertyName = "SQLBI_BRAVO_ManageDatesConfiguration";

    private const string Configuration = $$"""
        {
          "templateUri": "{{TemplateUri}}",
          "isCurrent": false,
          "isCustom": false,
          "name": "Config-07",
          "description": "Weekly calendar",
          "isoFormat": "it-IT",
          "isoTranslation": "it-IT",
          "autoScan": 1,
          "onlyTablesColumns": ["Sales", "'Sales'[Order Date]"],
          "exceptTablesColumns": [],
          "isoCountry": "IT",
          "firstYear": 2020,
          "autoNaming": 1,
          "targetMeasures": ["Total Amount"],
          "defaults": {
            "firstFiscalMonth": 7,
            "firstDayOfWeek": 1,
            "workingDayType": "Working day",
            "nonWorkingDayType": "Non-working day",
            "typeStartFiscalYear": 1,
            "quarterWeekType": 454,
            "weeklyType": 1
          },
          "dateAvailable": true,
          "dateEnabled": true,
          "dateTableName": "Date",
          "dateTableValidation": 1,
          "dateReferenceTableName": "DateAutoTemplate",
          "dateReferenceTableValidation": 1,
          "holidaysAvailable": true,
          "holidaysEnabled": true,
          "holidaysTableName": "Holidays",
          "holidaysTableValidation": 1,
          "holidaysDefinitionTableName": "HolidaysDefinition",
          "holidaysDefinitionTableValidation": 1,
          "timeIntelligenceAvailable": true,
          "timeIntelligenceEnabled": true
        }
        """;

    public static Model Create()
    {
        var model = SampleVpaxFile.CreateDatabase().Model;
        ApplyTo(model);

        return model;
    }

    /// <summary>
    /// Adds the tables and stores the options, as Bravo 1.0.14 does. It leaves out the columns of the tables.
    /// </summary>
    public static void ApplyTo(Model model)
    {
        AddTable(model, "Date", "Dates");
        AddTable(model, "DateAutoTemplate", "Dates");
        AddTable(model, "Holidays", "Holidays");
        AddTable(model, "HolidaysDefinition", "Holidays");
        SetConfiguration(model, Configuration);
    }

    public static void SetConfiguration(Model model, string json)
    {
        model.ExtendedProperties.Clear();
        model.ExtendedProperties.Add(new JsonExtendedProperty
        {
            Name = PropertyName,
            Value = json,
        });
    }

    public static void SetOption(Model model, string name, JsonNode value)
    {
        var property = (JsonExtendedProperty)model.ExtendedProperties[PropertyName];
        var configuration = JsonNode.Parse(property.Value)!;
        configuration[name] = value;
        SetConfiguration(model, configuration.ToJsonString());
    }

    private static void AddTable(Model model, string name, string template)
    {
        model.Tables.Add(new Table
        {
            Name = name,
            Partitions =
            {
                new Partition
                {
                    Name = name,
                    Source = new CalculatedPartitionSource
                    {
                        Expression = "CALENDARAUTO()",
                    },
                },
            },
            Annotations =
            {
                new Annotation
                {
                    Name = "SQLBI_Template",
                    Value = template,
                },
                new Annotation
                {
                    Name = "SQLBI_TemplateTable",
                    Value = name,
                },
            },
        });
    }
}

/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import * as sanitizeHtml from 'sanitize-html'
import { Utils } from '../helpers/utils'
import { i18n } from './i18n'
import { strings } from './strings'

// A template and the options to start from
export interface DateConfiguration {
    templateId?: string                             // Not set for a template that doesn't come with Bravo
    template?: DateTemplate                         // Internal use only - set by client
    name?: string
    isCurrent: boolean                              // True if the options were last applied to the model
    holidaysAvailable: boolean                      // True if the template can add holidays
    timeIntelligenceAvailable: boolean              // True if the template can add time intelligence
    options: DateOptions
}

// What the user can choose. The API refuses any other option.
export interface DateOptions {

    defaults: DateDefaults                          // The options that only some templates have

    // Localization
    isoFormat?: string                              // Format of the dates: e.g. 2/21/2022 vs 21/02/2022
    isoTranslation?: string                         // Translation of periods: e.g. Month vs Mese

    // Date interval
    scanMode: DateScanMode
    scanColumns: string[]                           // Tables and columns, used only if the user chooses them
    firstYear?: number                              // Force first year of the interval
    lastYear?: number                               // Force last year of the interval

    // Dates
    dateTableName?: string
    dateReferenceTableName?: string

    // Holidays
    holidaysEnabled: boolean
    holidaysTableName?: string
    holidaysDefinitionTableName?: string
    isoCountry?: string                             // The country to use for holidays

    // Time Intelligence
    timeIntelligenceEnabled: boolean
    autoNaming?: AutoNaming                         // Where the name of a function goes: "YTD Amount" or "Amount YTD"
    targetMeasures: string[]                        // Measures to use for generating Time Intelligence functions
}

export interface DateDefaults {
    firstFiscalMonth?: number
    firstDayOfWeek?: DayOfWeek
    typeStartFiscalYear?: TypeStartFiscalYear
    quarterWeekType?: QuarterWeekType
    weeklyType?: WeeklyType
}

export enum DateScanMode {
    Full = "full",
    SelectedColumns = "selectedColumns",
    ActiveRelationships = "activeRelationships",
    InactiveRelationships = "inactiveRelationships",
    Combined = "combined"                           // Set only by custom templates. The page's list doesn't have it, so the page shows Full
}

export enum AutoNaming {
    Suffix = "suffix",
    Prefix = "prefix"
}

export enum TableNameStatus {
    Available = "available",
    Replaceable = "replaceable",                    // A calculated table has the name and will be replaced
    Taken = "taken",
    Invalid = "invalid"
}

// The engine ignores the case of the names.
export function isSameTableName(name: string | undefined, otherName: string | undefined): boolean {
    return (name?.toLowerCase() === otherName?.toLowerCase());
}

// In the order of the days in Date.getDay()
export const DaysOfWeek = ["sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday"] as const;
export type DayOfWeek = typeof DaysOfWeek[number];

export enum TypeStartFiscalYear {
    FirstDayOfFiscalYear = "firstDayOfFiscalYear",
    LastDayOfFiscalYear = "lastDayOfFiscalYear"
}

export enum QuarterWeekType {
    Weekly445 = "weekly445",
    Weekly454 = "weekly454",
    Weekly544 = "weekly544"
}

export enum WeeklyType {
    Last = "last",
    Nearest = "nearest"
}

export let HolidaysCountries: string[][] = [
    ["AU", "Australia"],
    ["AT", "Austria"],
    ["BE", "Belgium"],
    ["BR", "Brazil"],
    ["CA", "Canada"],
    ["CN", "China"],
    ["DK", "Denmark"],
    ["FR", "France"],
    ["DE", "Germany"],
    ["IS", "Iceland"],
    ["IT", "Italy"],
    ["JP", "Japan"],
    ["NL", "Netherlands"],
    ["NO", "Norway"],
    ["PT", "Portugal"],
    ["RU", "Russia"],
    ["ES", "Spain"],
    ["SE", "Sweden"],
    ["GB", "United Kingdom"],
    ["US", "United States"],
];

export enum DateTemplateType {
    User = 0,
    Organization = 1,
}

export interface DateTemplate {
    type: DateTemplateType
    path?: string
    name?: string
    description?: string
    workspacePath?: string
    workspaceName?: string
    hasWorkspace?: boolean
    hasPackage?: boolean
}

export function sanitizeTemplates(templates: DateTemplate[]) {
    let sanitized: DateTemplate[] = [];
    templates.forEach(template => {
        template.name = (template.name ?
            sanitizeHtml(template.name, { allowedTags: [], allowedAttributes: {}}) :
            i18n(strings.devDefaultTemplateName)
        );
        sanitized.push(template);
    });
    return sanitized;
}

export function dateConfigurationName(dateConfiguration: DateConfiguration) {
    let name = dateConfiguration.name || i18n(strings.devDefaultTemplateName);
    const nameStr = `manageDatesTemplateName${Utils.Text.pascalCase(name)}`;
    if (nameStr in strings)
        name = i18n((<any>strings)[nameStr]); 

    if (dateConfiguration.template) {
        if (dateConfiguration.template.name)
            name = dateConfiguration.template.name;

        name += ` (${i18n(strings[`devTemplatesType${dateConfiguration.template.type == DateTemplateType.User ? "User" : "Organization"}`])})`;
    }

    if (dateConfiguration.isCurrent)
        name += ` (${i18n(strings.manageDatesTemplateNameCurrent)})`;

    return name;
}
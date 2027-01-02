/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { ProblemDetails } from '../controllers/host'
import { Utils } from '../helpers/utils'
import { i18n } from './i18n'
import { strings } from './strings'

// A template and the options to start from
export interface DateConfiguration {
    templateId?: string                             // Not set for a template that Bravo doesn't have
    templateType?: DateTemplateType                 // Set only for the lists of the organization and of the user
    name?: string
    isCustom: boolean                               // True if the template doesn't come with Bravo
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
    Custom = "custom"                               // Set only by custom templates. The page's list doesn't have it, so the page shows Full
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
    User = "user",
    Organization = "organization"
}

// A template that comes with Bravo
export interface DateTemplate {
    id: string
    name?: string
}

// A template of the user or of the organization, as the options show it. The page identifies it by its ID.
export interface CustomDateTemplate {
    id: string
    type: DateTemplateType
    name?: string
    path?: string                                   // Only to display, like the next one
    workspacePath?: string                          // Set if the user can edit the template in Visual Studio Code
    problem?: ProblemDetails                        // The reason why Bravo can't use the template
}

// The name can come from a file or a report of somebody else, so always show it as text, never as HTML.
export function dateTemplateName(name: string | undefined, type?: DateTemplateType): string {
    const displayName = name || i18n(strings.devDefaultTemplateName);

    return (type ? `${displayName} (${dateTemplateTypeName(type)})` : displayName);
}

export function dateTemplateTypeName(type: DateTemplateType): string {
    return i18n(type == DateTemplateType.User ? strings.devTemplatesTypeUser : strings.devTemplatesTypeOrganization);
}

export function builtInDateTemplateName(name: string | undefined): string {
    const displayName = dateTemplateName(name);
    const nameStr = `manageDatesTemplateName${Utils.Text.pascalCase(displayName)}`;

    return (nameStr in strings ? i18n((<any>strings)[nameStr]) : displayName);
}

export function dateConfigurationName(dateConfiguration: DateConfiguration) {
    let name = (dateConfiguration.isCustom ?
        dateTemplateName(dateConfiguration.name, dateConfiguration.templateType) :
        builtInDateTemplateName(dateConfiguration.name)
    );

    if (dateConfiguration.isCurrent)
        name += ` (${i18n(strings.manageDatesTemplateNameCurrent)})`;

    return name;
}

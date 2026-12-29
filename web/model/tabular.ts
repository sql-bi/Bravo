/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

export interface TabularDatabase {
    model: TabularDatabaseInfo
    measures: TabularMeasure[]
    features: TabularDatabaseFeature
    featureUnsupportedReasons?: TabularDatabaseFeatureUnsupportedReason
}

export interface TabularDatabaseModel {
    columns: TabularColumn[]
    tables: TabularTable[]
}
export interface TabularDatabaseInfo extends TabularDatabaseModel {
    etag?:	string
    culture?: string
    hasAutoDateTables?: boolean // Power BI Desktop has added the tables of its auto date/time option
    isReadOnly?: boolean
    isForReportServer?: boolean // The report is open in Power BI Desktop for Report Server
    tablesCount?: number
    columnsCount: number
    maxRows?: number
    size: number
    unreferencedCount: number
    autoLineBreakStyle?: DaxLineBreakStyle
}
export interface TabularTable {
    name?: string
    rowsCount?: number
    size?: number
    isDateTable?: boolean
    isCreatedByManageDates?: boolean
    isDirectQuery?: boolean
    isHidden?: boolean
    hasColumns?: boolean // A table without columns has only measures
    isQueryable?: boolean // The engine can return its rows
}
export interface TabularColumn {
    name?: string
    columnName?: string
    tableName?: string
    columnCardinality?: number
    size?: number
    weight?: number
    isReferenced?: boolean
    isHidden?: boolean
    dataType?: string
}

export interface TabularMeasure {
    name?:	string
    tableName?:	string
    expression?: string
    displayFolder?: string
    lineBreakStyle?: DaxLineBreakStyle
    isHidden?: boolean
    isCreatedByManageDates?: boolean
}

export interface DaxError {
    line: number
    column: number
    message?: string
}


export enum DaxLineBreakStyle {
    None = 0, 
    InitialLineBreak = 1, 
    Auto = 2
}

// The formatting options that affect a preview, as the user sets them. A preview made with other ones is out of date.
export interface PreviewOptions {
    region: string
    lineStyle: number
    spacingStyle: number
}

export interface FormattedMeasure extends TabularMeasure {
    errors?: DaxError[]
    options: PreviewOptions
}

export function daxName(tableName: string, columnName: string) {
    return `'${tableName}'[${columnName}]`;
}

export enum TabularDatabaseFeature {
    None = 0,

    AnalyzeModelPage = 1 << 100,
    AnalyzeModelSynchronize = 1 << 101,
    AnalyzeModelExportVpax = 1 << 102,
    AnalyzeModelDeobfuscateVpax = 1 << 103,
    AnalyzeModelAll = AnalyzeModelPage | AnalyzeModelSynchronize | AnalyzeModelExportVpax,

    FormatDaxPage = 1 << 200,
    FormatDaxSynchronize = 1 << 201,
    FormatDaxUpdateModel = 1 << 202,
    FormatDaxDeobfuscateVpax = 1 << 203,
    FormatDaxAll = FormatDaxPage | FormatDaxSynchronize | FormatDaxUpdateModel,

    ManageDatesPage = 1 << 300,
    ManageDatesSynchronize = 1 << 301,
    ManageDatesUpdateModel = 1 << 302,
    ManageDatesAll = ManageDatesPage | ManageDatesSynchronize | ManageDatesUpdateModel,

    ExportDataPage = 1 << 400,
    ExportDataSynchronize = 1 << 401,
    ExportDataAll = ExportDataPage | ExportDataSynchronize,

    AllUpdateModel = FormatDaxUpdateModel | ManageDatesUpdateModel,
    AllSynchronize = AnalyzeModelSynchronize | FormatDaxSynchronize | ManageDatesSynchronize | ExportDataSynchronize,
    All = AnalyzeModelAll | FormatDaxAll | ManageDatesAll | ExportDataAll,
}

export enum TabularDatabaseFeatureUnsupportedReason {
    None = 0,
    ReadOnly = 1 << 1,
    MetadataOnly = 1 << 2,
    XmlaEndpointNotSupported = 1 << 3,
    ManageDatesAutoDateTimeEnabled = 1 << 300,
    ManageDatesPBIDesktopModelOnly = 1 << 301,
    ManageDatesEmptyTableCollection = 1 << 302,
}

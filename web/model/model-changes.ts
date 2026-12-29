/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/
// The values of a row by the name of the column
export type SampleRow = { [column: string]: any };

export interface ModelChanges {
    removedTables: TableChanges[]
    modifiedTables: TableChanges[]
}

export interface TableChanges {
    name: string
    isHidden: boolean
    expression?: string
    sampleRows?: SampleRow[]
    columns: ColumnChanges[]
    measures: MeasureChanges[]
    hierarchies: HierarchyChanges[]
}
export interface ColumnChanges {
    name: string
    isHidden: boolean
    dataType?: string
}

export interface MeasureChanges {
    name: string
    isHidden: boolean
    expression?: string
    displayFolder?: string
}

export interface HierarchyChanges {
    name: string
    isHidden: boolean
    levels: string[]
}

export enum ChangeType {
    Added,
    Modified,
    Deleted
}
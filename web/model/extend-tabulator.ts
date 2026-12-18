/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { Tabulator } from 'tabulator-tables';
import { Utils } from '../helpers/utils';

export interface TabulatorTreeChildrenFilterParams {
    column: string
    comparison: "like" | "="
    value: string
}

export function tabulatorTreeChildrenFilter(data: any, params: TabulatorTreeChildrenFilterParams): boolean {

    const match = (fieldValue: string, comparison: string, value: string): boolean => {
        if (comparison == "=") {
            return (fieldValue.toLowerCase() == value.toLowerCase());
        } else if (comparison == "like") {
            return (fieldValue.toLowerCase().includes(value.toLowerCase()));
        } else {
            return false;
        }
    };
    
    const matchNode = (node: any): boolean => {
        if ((params.column in node) && match(node[params.column], params.comparison, params.value)) {
            return true;
        } else {
            if (("_children" in node) && Utils.Obj.isArray(node._children)) {
                for (let i = 0; i < node._children.length; i++) {
                    if (matchNode(node._children[i])) 
                        return true;
                }
            }
            return false;
        }
    };

    return matchNode(data);
}

/**
 * Shows the cell's value in its tooltip as text. With tooltip: true, Tabulator would put the value into the page as
 * HTML.
 */
export function tabulatorTextTooltip(event: MouseEvent, cell: Tabulator.CellComponent) {
    return textElement(cell.getValue());
}

/**
 * Column definitions for autoColumns that show the data's keys and values as text. Tabulator would put each key into
 * its column's header as HTML.
 */
export function tabulatorTextColumns(columns: Tabulator.ColumnDefinition[]): Tabulator.ColumnDefinition[] {
    return columns.map(column => ({
        ...column,
        titleFormatter: () => new Text(column.title),
        headerTooltip: () => textElement(column.title),
        tooltip: tabulatorTextTooltip,
    }));
}

/**
 * An element that holds the value as text, or null when there's nothing to show, so that Tabulator shows no tooltip.
 */
function textElement(value: unknown) {
    if (value === null || value === undefined || value === "")
        return null;

    const element = document.createElement("div");
    element.textContent = String(value);
    return element;
}

export function tabulatorGetAllRows(table: Tabulator) {

    let rows: Tabulator.RowComponent[] = [];

    const traverseRow = (row: Tabulator.RowComponent) => {
        rows.push(row);

        let children = row.getTreeChildren();
        if (children && children.length){
            for (let childrenRow of children)
                traverseRow(childrenRow);
        }
    }

    for (let row of table.getRows())
        traverseRow(row);

    return rows;
}
/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { Tabulator } from 'tabulator-tables';
import { DataExport, ExportedTable, ExportFormat } from '../controllers/host';
import { Utils, _ } from '../helpers/utils';
import { host } from '../main';
import { AppError } from '../model/exceptions';
import { i18n } from '../model/i18n';
import { strings } from '../model/strings';
import { ErrorAlert } from './error-alert';
import { Scene } from './scene';

export class ExportedScene extends Scene {

    dataExport: DataExport;
    format: ExportFormat;
    tables: ExportedTable[];

    constructor(id: string, container: HTMLElement, dataExport: DataExport, format: ExportFormat, tables: ExportedTable[]) {
        super(id, container, "");
        this.element.classList.add("exported-data");

        this.dataExport = dataExport;
        this.format = format;
        this.tables = tables;
        this.render();
    }

    render() {
        super.render();

        // An export stops at the first error, so this scene appears only when all the tables have been exported.
        const count = this.tables.length;
        const openText = (this.format == ExportFormat.excel ? strings.exportDataOpenFile : strings.exportDataOpenFolder);
        const hasTruncatedTables = this.tables.some(table => this.isTruncated(table));
        let html = `
            <div class="success">
                <div class="success-message">

                    <div class="job-message">
                        <div class="icon big icon-${hasTruncatedTables ? "alert" : "completed"}"></div>
                        <p>${i18n(strings.exportDataSuccessSceneMessage, { count: count, total: count })}</p>
                        <p>
                            <span class="open-path link">${i18n(openText)}</span>
                        </p>
                    </div>

                    <div class="table"></div>
                </div>

                <div class="scene-action">
                    <div class="dismiss button">${i18n(strings.doneCtrlTitle)}</div>
                </div>
            </div>
        `;
        this.element.insertAdjacentHTML("beforeend", html);

        _(".dismiss", this.element).addEventListener("click", e => {
            e.preventDefault();
            this.pop();
        });

        _(".open-path", this.element).addEventListener("click", e => {
            e.preventDefault();

            host.openExport(this.dataExport)
                .catch((error: AppError) => {
                    new ErrorAlert(error).show();
                });
        });

        this.updateTable();
    }

    updateTable() {

        const columns: Tabulator.ColumnDefinition[] = [
            {
                title: "",
                hozAlign: "center",
                resizable: false,
                width: 40,
                cssClass: "job-status",
                sorter: (a, b, aRow, bRow) => {
                    const getKey = (row: Tabulator.RowComponent) => {
                        const table = <ExportedTable>row.getData();
                        return `${this.isTruncated(table) ? 1 : 0}_${table.name}`.toLowerCase();
                    };
                    return getKey(aRow).localeCompare(getKey(bRow));
                },
                formatter: cell => {
                    const table = <ExportedTable>cell.getData();
                    const icon = (this.isTruncated(table) ? "alert" : "completed");

                    return `<div class="icon icon-${icon}" title="${this.getStatus(table)}"></div>`;
                }
            },
            {
                field: "name",
                resizable: false,
                width: 150,
                title: i18n(strings.tableColTable),
                cssClass: "table-name",
            },
            {
                field: "rowCount",
                resizable: false,
                width: 100,
                title: i18n(strings.tableColRows),
                hozAlign: "right",
                cssClass: "table-rows",
                formatter: cell => Utils.Format.compress(cell.getValue()),
            },
        ];

        const tableConfig: Tabulator.Options = {
            maxHeight: "80%",
            layout: "fitColumns",
            placeholder: " ", // This fixes scrollbar appearing with empty tables
            initialSort: [
                { column: "name", dir: "asc" },
            ],
            rowFormatter: row => {
                if (this.isTruncated(row.getData()))
                    row.getElement().classList.add("row-highlighted");
            },
            columns: columns,
            data: this.tables
        };

        new Tabulator(`#${this.element.id} .table`, tableConfig);
    }

    isTruncated(table: ExportedTable): boolean {
        return table.rowsTruncated || table.textTruncated;
    }

    getStatus(table: ExportedTable): string {
        if (!this.isTruncated(table))
            return i18n(strings.columnExportedCompleted);

        const reasons = [];
        if (table.rowsTruncated)
            reasons.push(i18n(strings.columnExportedTruncated));
        if (table.textTruncated)
            reasons.push(i18n(strings.columnExportedTextTruncated));

        return reasons.join(" ");
    }

}

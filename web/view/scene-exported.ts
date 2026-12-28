/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { Tabulator } from 'tabulator-tables';
import { DataExport, ExportedTable } from '../controllers/host';
import { Utils, _ } from '../helpers/utils';
import { host } from '../main';
import { AppError } from '../model/exceptions';
import { i18n } from '../model/i18n';
import { strings } from '../model/strings';
import { ErrorAlert } from './error-alert';
import { Scene } from './scene';

export class ExportedScene extends Scene {

    dataExport: DataExport;
    tables: ExportedTable[];

    constructor(id: string, container: HTMLElement, dataExport: DataExport, tables: ExportedTable[]) {
        super(id, container, "");
        this.element.classList.add("exported-data");

        this.dataExport = dataExport;
        this.tables = tables;
        this.render();
    }

    render() {
        super.render();

        // An export stops at the first error, so this scene appears only when all the tables have been exported.
        const count = this.tables.length;
        let html = `
            <div class="success">
                <div class="success-message">

                    <div class="job-message">
                        <div class="icon big icon-completed"></div>
                        <p>${i18n(strings.exportDataSuccessSceneMessage, { count: count, total: count })}</p>
                        <p>
                            <span class="open-path link">${i18n(strings.exportDataOpenFolder)}</span>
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

            host.openExportFolder(this.dataExport)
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
                headerSort: false,
                formatter: () => `<div class="icon icon-completed" title="${i18n(strings.columnExportedCompleted)}"></div>`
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
            columns: columns,
            data: this.tables
        };

        new Tabulator(`#${this.element.id} .table`, tableConfig);
    }

}

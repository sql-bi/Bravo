/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { DataExport, ExportedTable } from '../controllers/host';
import { host } from '../main';
import { i18n } from '../model/i18n';
import { strings } from '../model/strings';
import { TabularTable } from '../model/tabular';
import { LoaderScene } from './scene-loader';

export class ExportingScene extends LoaderScene {

    static PollingInterval = 500;

    pollingInterval: number;
    tables: TabularTable[];
    maxRowCount: number;

    // The tables are in the order in which the host exports them. The host stops at maxRowCount rows for each one.
    constructor(id: string, container: HTMLElement, tables: TabularTable[], maxRowCount: number, onBack: () => void) {
        super(id, container, i18n(strings.exportDataStartExporting), onBack, true);

        this.tables = tables;
        this.maxRowCount = maxRowCount;
    }

    // Shows the progress of an export until unfollow is called.
    follow(dataExport: DataExport) {
        this.pollingInterval = window.setInterval(() => this.poll(dataExport), ExportingScene.PollingInterval);
    }

    // Call this when the export ends for any reason. Closing the tab doesn't destroy its scenes.
    unfollow() {
        window.clearInterval(this.pollingInterval);
    }

    async poll(dataExport: DataExport) {
        try {
            const table = await host.getExportedTable(dataExport);
            if (!table || this.destroyed) return;

            // i18n treats the values as HTML and would change a name such as "R&D", so add the name afterwards.
            const placeholder = "{table}";
            const title = i18n(strings.exportDataExporting, { table: placeholder }).replace(placeholder, () => table.name);
            this.update(title, Math.max(0.05, this.getProgress(table)));
        } catch (ignore) {
            // The export itself reports what goes wrong.
        }
    }

    // Returns the share of the rows that have been exported, from 0 to 1. The model doesn't say how many rows a
    // DirectQuery table has, so the progress stays the same while the host exports one.
    getProgress(currentTable: ExportedTable): number {
        const index = this.tables.findIndex(table => table.name == currentTable.name);
        const rowCounts = this.tables.map(table => Math.min(table.rowsCount, this.maxRowCount));
        const sum = (counts: number[]) => counts.reduce((total, count) => total + count, 0);
        const total = sum(rowCounts);
        if (!total) return 0;

        const currentRows = Math.min(currentTable.rowCount, rowCounts[index]);
        return (sum(rowCounts.slice(0, index)) + currentRows) / total;
    }
}

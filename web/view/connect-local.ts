/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { PickedFile } from '../controllers/host';
import { app, host, pbiDesktop } from '../main';
import { Utils, _, __ } from '../helpers/utils';
import { Doc, DocType } from '../model/doc';
import { strings } from '../model/strings';
import { PBIDesktopReport } from '../model/pbi-report';
import { deepEqual } from 'fast-equals';
import { Tabulator } from 'tabulator-tables';
import { ConnectMenuItem } from './connect-item';
import { i18n } from '../model/i18n';

export class ConnectLocal extends ConnectMenuItem {

    table: Tabulator;
    tableId: string;
    unopenedReports: PBIDesktopReport[];
    browsing = false;
    openingFile: PickedFile | null = null;

    render(element: HTMLElement) {
        super.render(element);

        this.tableId = Utils.DOM.uniqueId();

        let html = `
            <div class="list">
                <div id="${this.tableId}" class="table"></div>
                <span class="browse-reports link">${i18n(strings.connectBrowse)}...</span>
            </div>
        `;
        this.element.insertAdjacentHTML("beforeend", html);

        // Browse
        _(".browse-reports", this.element).addEventListener("click", e => {
            e.preventDefault();
            this.browse();
        });

        pbiDesktop.on("poll", () => {
            if (!this.element.hidden)
                this.updateTable();
        }, this.dialog.id);
    }

    updateTable() {

        const unopenedReports = pbiDesktop.reports.filter(report =>
            !report.isLoading &&
            !this.dialog.openDocIds.includes(Doc.getId(DocType.pbix, report)));

        // New rows would lose the one that the user selected.
        if (this.table && deepEqual(unopenedReports, this.unopenedReports)) return;
        this.unopenedReports = unopenedReports;

        if (this.table) {

            if (!unopenedReports.length) {
                this.table.clearData();
            } else {
                this.table.replaceData(unopenedReports);
            }

            this.dialog.okButton.toggleAttr("disabled", true);
            
        } else {
            this.table = new Tabulator(`#${this.tableId}`, {
                renderVertical: "basic",
                height: "calc(100% - 28px)",
                headerVisible: false,
                layout: "fitColumns",
                placeholder: i18n(strings.errorReportsEmptyListing),
                initialSort:[
                    {column: "name", dir: "asc"}, 
                ],
                rowFormatter: row => {
                    row.getElement().classList.toggle("row-disabled", (<PBIDesktopReport>row.getData()).hasLiveConnection);
                },
                columns: [
                    { 
                        field: "name", 
                        formatter: (cell) => {
                            // The name comes from the window title of another program, so don't put it into the markup.
                            const report = <PBIDesktopReport>cell.getData();
                            const name = document.createElement("span");
                            name.classList.add(report.hasLiveConnection ? "icon-alert" : "icon-pbix");
                            name.textContent = report.name;
                            if (report.hasLiveConnection)
                                name.title = i18n(strings.errorReportLiveConnection);
                            return name;
                        }
                    }
                ],
                data: unopenedReports,
            });

            this.table.on("rowClick", (e, row) => {
                this.deselectRows();

                let report = <PBIDesktopReport>row.getData();
                if (report.hasLiveConnection) return;

                this.dialog.data.doc = new Doc(report.name, DocType.pbix, report);
                
                let rowElement = row.getElement();
                rowElement.classList.add("row-active");
                this.dialog.okButton.toggleAttr("disabled", false);
            });
            this.table.on("rowDblClick", (e, row) => {
                if (this.dialog.data.doc)
                    this.dialog.trigger("action", "ok");
            });
        }
    }
    
    deselectRows() {
        this.dialog.data.doc = null;
        __(".tabulator-row.row-active", this.element).forEach((el: HTMLElement) => {
            el.classList.remove("row-active");
        });
        this.dialog.okButton.toggleAttr("disabled", true);
    }

    appear() {
        this.dialog.okButton.toggle(true);

        // Use timeout to avoid animation interfering with selection
        window.setTimeout(()=>{ 
            this.deselectRows(); 
            pbiDesktop.poll().then(()=> {
                if (this.table)
                    this.table.redraw(true)
            });
        }, 0);
    }

    async browse() {
        // The second click of a double-click would open another dialog.
        if (this.browsing) return;
        this.browsing = true;

        try {
            const file = await host.pickPbixFile();
            // The user can close the "Open" dialog just before the file dialog appears.
            if (file && this.element)
                await this.openFile(file);
        } catch (error) {
            if (!error.requestAborted)
                app.showError(error);
        } finally {
            this.browsing = false;
        }
    }

    async openFile(file: PickedFile) {
        this.openingFile = file;
        const notice = this.showNotice();

        try {
            const report = await host.openPbixFile(file);
            if (report) {
                this.dialog.data.doc = new Doc(report.name, DocType.pbix, report);
                this.dialog.trigger("action", "ok");
            }
        } finally {
            this.openingFile = null;
            notice.remove();
        }
    }

    stopOpeningFile() {
        if (this.openingFile)
            host.abortOpenPbixFile(this.openingFile);
    }

    showNotice() {
        let overlay = document.createElement("div");
        overlay.classList.add("observing");
        overlay.innerHTML = `
            <div class="notice">
                <div class="waiting-logo icon-powerbi"></div>
                <p>
                    ${i18n(strings.powerBiObserving)} 
                    <span class="cancel-observing link">${i18n(strings.powerBiObservingCancel)}</span>
                </p>
            </div>
        `;
        _(".list", this.element).append(overlay);

        _(".cancel-observing", overlay).addEventListener("click", e => {
            e.preventDefault();
            this.stopOpeningFile();
        });

        return overlay;
    }

    destroyTable() {
        if (this.table) {
            this.table.destroy();
            this.table = null;
        }
    }

    destroy() {
        pbiDesktop.off("poll", this.dialog.id);
        this.stopOpeningFile();
        this.destroyTable();
        super.destroy();
    }
}
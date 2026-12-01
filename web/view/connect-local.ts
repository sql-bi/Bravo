/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { host, pbiDesktop } from '../main';
import { Utils, _, __ } from '../helpers/utils';
import { Doc, DocType } from '../model/doc';
import { strings } from '../model/strings';
import { PBIDesktopReport } from '../model/pbi-report';
import { Tabulator } from 'tabulator-tables';
import { ConnectMenuItem } from './connect-item';
import { i18n } from '../model/i18n';

export class ConnectLocal extends ConnectMenuItem {

    table: Tabulator;
    tableBuilt = false;
    tableId: string;

    // What the table shows when it has no row. Tabulator writes a placeholder given as a string with innerHTML,
    // and keeps the one given as an element: the text of an element changes with the error of the last request.
    placeholder: HTMLElement;
    waitForReportOpenTimeout: number;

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

            this.waitForReportOpen();
            host.openPBIX()
                .then(report => {
                    if (report) {
                        this.dialog.data.doc = new Doc(report.reportName, DocType.pbix, report);
                        window.setTimeout(()=>{
                            this.dialog.trigger("action", "ok");
                        }, 3000); // The timeout is needed to avoid the 'Power BI Desktop process is opening...' error
                    } else {
                        this.stopWaitingForReportOpen();
                    }
                })
                .catch(ignore=>{
                    this.stopWaitingForReportOpen();
                });
        });

        let updateOnChange = false;
        pbiDesktop.on("poll", (changed: boolean) => {
            if (this.element.hidden) {
                updateOnChange = false;
            } else {
                if (!updateOnChange || changed) {
                    this.updateTable();
                    updateOnChange = true;
                }
            }
        }, this.dialog.id);
    }

    updateTable() {

        // After a failed request the table shows why, and no report: the list is the one of an earlier request
        let unopenedReports = (pbiDesktop.error ? [] : pbiDesktop.reports.filter(report => (this.dialog.openDocIds.indexOf(Doc.getId(DocType.pbix, report)) == -1)));

        if (this.table) {

            // Tabulator builds a table in a task after its constructor, and until then it accepts no data: the
            // handler of tableBuilt calls this method again, and gives the table the list of that moment
            if (!this.tableBuilt) return;

            this.placeholder.textContent = (pbiDesktop.error ? pbiDesktop.error.message : i18n(strings.errorReportsEmptyListing));

            if (!unopenedReports.length) {
                this.table.clearData();
            } else {
                this.table.replaceData(unopenedReports);
            }

            this.dialog.okButton.toggleAttr("disabled", true);
            
        } else {
            // The class that Tabulator gives to the element that it makes of a string, which its style sheet styles
            this.placeholder = document.createElement("div");
            this.placeholder.classList.add("tabulator-placeholder-contents");

            this.table = new Tabulator(`#${this.tableId}`, {
                renderVertical: "basic",
                height: "calc(100% - 28px)",
                headerVisible: false,
                layout: "fitColumns",
                placeholder: this.placeholder,
                initialSort:[
                    {column: "reportName", dir: "asc"}, 
                ],
                columns: [
                    { 
                        field: "reportName", 
                        formatter: (cell) => {
                            // The name is the one of a file: it is text, never markup
                            let report = <PBIDesktopReport>cell.getData();
                            let name = document.createElement("span");
                            name.classList.add("icon-pbix");
                            name.textContent = report.reportName;
                            return name;
                        }
                    }
                ]
            });

            this.table.on("tableBuilt", () => {
                this.tableBuilt = true;
                this.updateTable();
            });
            this.table.on("rowClick", (e, row) => {
                this.deselectRows();

                let report = <PBIDesktopReport>row.getData();
                this.dialog.data.doc = new Doc(report.reportName, DocType.pbix, report);
                
                let rowElement = row.getElement();
                rowElement.classList.add("row-active");
                this.dialog.okButton.toggleAttr("disabled", false);
            });
            this.table.on("rowDblClick", (e, row) => {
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
                if (this.table && this.tableBuilt)
                    this.table.redraw(true)
            });
        }, 0);
    }

    waitForReportOpen() {

        window.clearTimeout(this.waitForReportOpenTimeout);
        this.waitForReportOpenTimeout = window.setTimeout(()=>{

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
                this.stopWaitingForReportOpen();
            });
        }, 3000);
    }

    stopWaitingForReportOpen() {
        host.abortOpenPBIX();
        window.clearTimeout(this.waitForReportOpenTimeout);
        if (this.element)
            _(".observing", this.element).remove();
    }

    destroyTable() {
        if (this.table) {
            this.table.destroy();
            this.table = null;
            this.tableBuilt = false;
        }
    }

    destroy() {
        pbiDesktop.off("poll", this.dialog.id);
        this.stopWaitingForReportOpen();
        this.destroyTable();
        super.destroy();
    }
}
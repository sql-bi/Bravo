/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { host, logger, pbiDesktop } from '../main';
import { FileType } from '../generated/bravo';
import { AppError } from '../model/exceptions';
import { Utils, _, __ } from '../helpers/utils';
import { Doc, DocType } from '../model/doc';
import { strings } from '../model/strings';
import { PBIDesktopReport } from '../model/pbi-report';
import { Tabulator } from 'tabulator-tables';
import { ConnectMenuItem } from './connect-item';
import { ErrorAlert } from './error-alert';
import { i18n } from '../model/i18n';

export class ConnectLocal extends ConnectMenuItem {

    table: Tabulator;
    tableBuilt = false;
    tableId: string;

    // The Tabulator placeholder is an element, not a string. Tabulator reads a string placeholder only once, from
    // its options, and writes it with innerHTML, whereas this element's text is updated from pbiDesktop.error.
    placeholder: HTMLElement;
    browsing = false;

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
            this.browseReport();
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

        // After a failed request, the table has no rows and the placeholder shows the error message.
        // pbiDesktop.reports still holds the list from an earlier request
        let unopenedReports = (pbiDesktop.error ? [] : pbiDesktop.reports.filter(report => (this.dialog.openDocIds.indexOf(Doc.getId(DocType.pbix, report)) == -1)));

        if (this.table) {

            // Tabulator accepts data only after its tableBuilt event, whose handler calls this method again
            if (!this.tableBuilt) return;

            this.placeholder.textContent = (pbiDesktop.error ? pbiDesktop.error.message : i18n(strings.errorReportsEmptyListing));

            if (!unopenedReports.length) {
                this.table.clearData();
            } else {
                this.table.replaceData(unopenedReports);
            }

            this.dialog.okButton.toggleAttr("disabled", true);
            
        } else {
            // The class that Tabulator assigns to a string placeholder, styled by tabulator.css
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
                            // The report name is a file name, so it's set with textContent, never as markup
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

    // Prompts for a file in the Windows dialog, waits while Power BI Desktop opens it, and opens its report. The
    // wait can take minutes. Cancel, or closing the Connect dialog, aborts the request, but Power BI Desktop keeps
    // opening the file. A failure to open the file shows its error in a dialog
    browseReport() {
        if (this.browsing) return;
        this.browsing = true;

        host.chooseFile(FileType.PowerBIDesktopFile)
            .then(path => {
                // No path means the user canceled the Windows dialog. No Connect dialog means the user closed it in
                // the meantime
                if (!path || !this.dialog) return;

                this.showOpening();
                return host.openDesktopReport(path);
            })
            .then(report => {
                // No report means no file was opened, or the user closed Power BI Desktop while it was loading the
                // file. The Connect dialog stays as it was
                if (!report || !this.dialog) return;

                // The report as the list has it, in any connection mode. The document of a report that Bravo can't
                // connect to shows the reason, as it does when the user chooses the report in the list
                this.dialog.data.doc = new Doc(report.reportName, DocType.pbix, report);
                this.dialog.trigger("action", "ok");
            })
            .catch((error: AppError) => {
                if (error.requestAborted) return;

                const alert = new ErrorAlert(error);
                alert.show();
                logger.logError(error);
            })
            .finally(() => {
                this.browsing = false;
                this.hideOpening();
            });
    }

    showOpening() {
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
            host.abortOpenDesktopReport();
        });
    }

    hideOpening() {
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
        host.abortOpenDesktopReport();
        this.destroyTable();
        super.destroy();
    }
}
/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { auth, host } from '../main';
import { i18n } from '../model/i18n';
import { Utils, _, __ } from '../helpers/utils';
import { Doc, DocType } from '../model/doc';
import { strings } from '../model/strings';
import { DatasetEndorsement, PBIDataset } from '../model/pbi-dataset';
import { Tabulator } from 'tabulator-tables';
import { Loader } from '../helpers/loader';
import { ContextMenu } from '../helpers/contextmenu';
import { ConnectMenuItem } from './connect-item';
import { CopyError } from './copy-error';
import { AppError, signInRequiredProblem } from '../model/exceptions';
import { PowerBISignin } from './powerbi-signin';

// Power BI shows the endorsements in English in every language.
const endorsementNames: Record<DatasetEndorsement, string> = {
    none: "",
    promoted: "Promoted",
    certified: "Certified"
};

export class ConnectRemote extends ConnectMenuItem {

    table: Tabulator;
    listElement: HTMLElement;
    searchBox: HTMLInputElement;

    // Cancels the request for the list that is in progress, if any.
    private request: AbortController | null = null;

    render(element: HTMLElement) {
        super.render(element);

        this.element.insertAdjacentHTML("beforeend", `<div class="list"></div>`);
        this.listElement = _(".list", this.element);

        // If the sign-in of a remembered account has expired, the call asks the user to sign in again.
        if (auth.account)
            this.loadDatasets();
        else
            this.renderSignIn();
    }

    renderSignIn() {
        this.listElement.innerHTML = `
            <div class="quick-signin notice">
                <div>
                    <p>${i18n(strings.errorNotConnected)}</p>
                    <div class="signin button">${i18n(strings.signIn)}</div>
                </div>
            </div>
        `;

        _(".signin", this.listElement).addEventListener("click", e => {
            e.preventDefault();
            let button = <HTMLHtmlElement>e.currentTarget;
            button.toggleAttr("disabled", true);

            PowerBISignin.open()
                .then(isSignedIn => {
                    if (isSignedIn && this.element)
                        this.loadDatasets();
                })
                .finally(()=>{
                    button.toggleAttr("disabled", false);
                });
        });
    }

    async loadDatasets() {
        this.request?.abort();
        const request = this.request = new AbortController();
        const { signal } = request;
        this.destroyTable();
        this.deselectRows();
        // The datasets or an error replace the loader.
        new Loader(this.listElement, false);

        try {
            const datasets = await host.listDatasets(signal);
            if (!signal.aborted) this.renderDatasets(datasets);
        } catch (error) {
            if (signal.aborted) return;

            if ((<AppError>error).problemType == signInRequiredProblem)
                this.renderSignIn();
            else
                this.renderError(<AppError>error);
        }
    }

    renderError(error: AppError) {
        this.listElement.innerHTML = `
            <div class="notice">
                <div>
                    <p class="message"></p>
                    <p>${CopyError.html()}</p>
                    <div class="retry button button-alt">${i18n(strings.errorRetry)}</div>
                </div>
            </div>
        `;
        // The details come from the service or from the network, so show them as text, never as markup.
        _(".message", this.listElement).textContent = error.toString();
        CopyError.listen(this.listElement, error.toString(true, true, true, true));

        _(".retry", this.listElement).addEventListener("click", e => {
            e.preventDefault();
            this.loadDatasets();
        });
    }

    renderDatasets(datasets: PBIDataset[]) {
        const tableId = Utils.DOM.uniqueId();
        this.listElement.innerHTML = `
            <div class="toolbar">
                <div class="search">
                    <input type="search" placeholder="${i18n(strings.searchDatasetPlaceholder)}">
                </div>

                <div class="refresh ctrl icon-refresh" title="${i18n(strings.refreshCtrlTitle)}"></div>
            </div>
            <div id="${tableId}"></div>
        `;

        this.searchBox = <HTMLInputElement>_(".search input", this.listElement);
        ["keyup", "search", "paste"].forEach(listener => {
            this.searchBox.addEventListener(listener, e => {
                this.applyFilters();
            });
        });
        this.searchBox.addEventListener('contextmenu', e => {
            e.preventDefault();

            let el = <HTMLInputElement>e.currentTarget;
            let selection = el.value.substring(el.selectionStart, el.selectionEnd);
            ContextMenu.editorContextMenu(e, selection, el.value, el);
        });

        _(".refresh", this.listElement).addEventListener("click", e => {
            e.preventDefault();
            this.loadDatasets();
        });

        this.renderTable(tableId, datasets);
    }

    renderTable(id: string, datasets: PBIDataset[]) {

        const unopenedDatasets = datasets.filter(dataset => !this.dialog.openDocIds.includes(Doc.getId(DocType.dataset, dataset)));
        const emptyMessage = i18n(datasets.length ? strings.errorDatasetsAllOpen : strings.errorDatasetsEmpty);

        this.table = new Tabulator(`#${id}`, {
            maxHeight: "100%",
            layout: "fitColumns",
            // A search that finds nothing leaves the table empty.
            placeholder: (unopenedDatasets.length ? " " : emptyMessage),
            initialSort:[
                {column: "name", dir: "asc"},
            ],
            rowFormatter: row => {
                if ((<PBIDataset>row.getData()).isOnPremises)
                    row.getElement().classList.add("row-disabled");
            },
            columns: [
                {
                    title: "",
                    hozAlign:"center",
                    resizable: false,
                    width: 40,
                    cssClass: "column-icon",
                    formatter: (cell) => {
                        const dataset = <PBIDataset>cell.getData();
                        return (dataset.isOnPremises ?
                            `<div class="icon-alert" title="${i18n(strings.errorDatasetOnPremises)}"></div>` :
                            `<div class="icon-dataset"></div>`
                        );
                    },
                    sorter: (a, b, aRow, bRow, column, dir, sorterParams) => {
                        const datasetA = <PBIDataset>aRow.getData();
                        const datasetB = <PBIDataset>bRow.getData();
                        a = `${datasetA.isOnPremises ? "" : "_"}${datasetA.name}`;
                        b = `${datasetB.isOnPremises ? "" : "_"}${datasetB.name}`;
                        return String(a).toLowerCase().localeCompare(String(b).toLowerCase());
                    }
                },
                {
                    field: "name",
                    title: i18n(strings.connectDatasetsTableNameCol),

                },
                {
                    field: "endorsement",
                    width: 125,
                    title: i18n(strings.connectDatasetsTableEndorsementCol),
                    formatter: (cell) => {
                        const { endorsement } = <PBIDataset>cell.getData();
                        return (endorsement == "none" ? "" : `<span class="endorsement-badge icon-${endorsement}">${endorsementNames[endorsement]}</span>`);
                    },
                    sorter: (a, b, aRow, bRow, column, dir, sorterParams) => {
                        const datasetA = <PBIDataset>aRow.getData();
                        const datasetB = <PBIDataset>bRow.getData();
                        a = `${endorsementNames[datasetA.endorsement] || "zzz"}_${datasetA.name}`;
                        b = `${endorsementNames[datasetB.endorsement] || "zzz"}_${datasetB.name}`;
                        return String(a).toLowerCase().localeCompare(String(b).toLowerCase());
                    }
                },
                {
                    field: "owner",
                    width: 100,
                    title: i18n(strings.connectDatasetsTableOwnerCol),
                    cssClass: "column-owner",
                },
                {
                    field: "workspaceName",

                    title: i18n(strings.connectDatasetsTableWorkspaceCol)
                },
            ],
            data: unopenedDatasets
        });

        this.table.on("rowClick", (e, row) => {

            this.deselectRows();

            const dataset = <PBIDataset>row.getData();
            if (dataset.isOnPremises) return;

            this.dialog.data.doc = new Doc(dataset.name, DocType.dataset, dataset);

            let rowElement = row.getElement();
            rowElement.classList.add("row-active");
            this.dialog.okButton.toggleAttr("disabled", false);
        });
        this.table.on("rowDblClick", (e, row) => {
            if (this.dialog.data.doc)
                this.dialog.trigger("action", "ok");
        });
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
            if (this.table)
                this.table.redraw(true);
        }, 0);
    }

    applyFilters() {

        if (this.table) {
            this.table.clearFilter();

            if (this.searchBox.value)
                this.table.addFilter("name", "like", this.searchBox.value);
        }
    }

    destroyTable() {
        if (this.table) {
            this.table.destroy();
            this.table = null;
        }
    }

    destroy() {
        this.request?.abort();
        this.destroyTable();
        super.destroy();
    }

}

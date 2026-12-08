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
import { SemanticModelConnectionMode, SemanticModelEndorsement } from '../generated/bravo';
import { SemanticModel } from '../model/semantic-model';
import { Tabulator } from 'tabulator-tables';
import { Loader } from '../helpers/loader';
import { ContextMenu } from '../helpers/contextmenu';
import { ConnectMenuItem } from './connect-item';
import sanitizeHtml from 'sanitize-html';
import { AppError } from '../model/exceptions';
import { PowerBISignin } from './powerbi-signin';
import { DialogResponse } from './dialog';

export class ConnectRemote extends ConnectMenuItem {
    
    table: Tabulator;
    showUnsupported = false;
    listElement: HTMLElement;
    searchBox: HTMLInputElement;

    render(element: HTMLElement) {
        super.render(element);

        let html = `
            <div class="list">
            </div>
        `;
        this.element.insertAdjacentHTML("beforeend", html);
        this.listElement = _(".list", this.element);

        // The startup sign-in may still be running. Wait for it before choosing between the model list and the
        // sign-in prompt
        let loader = new Loader(this.listElement, false);
        auth.startupSignIn.then(() => {

            // The dialog may have closed while the startup sign-in was running
            if (!this.element) return;

            loader.remove();

            if (auth.signedIn)
                this.loadSemanticModels();
            else
                this.renderSignInPrompt();
        });
    }

    renderSignInPrompt() {
        this.listElement.innerHTML = `
            <div class="quick-signin notice">
                <div>
                    <p>${i18n(strings.errorNotConnected)}</p>
                    <div class="signin button">${i18n(strings.signIn)}</div>
                </div>
            </div>
        `;

        _(".signin", this.element).addEventListener("click", e => {
            e.preventDefault();
            let button = <HTMLHtmlElement>e.currentTarget;
            button.toggleAttr("disabled", true);

            let signinDialog = new PowerBISignin();
            signinDialog.show()
                .then((response: DialogResponse) => {
                    if (response.action == "signin")
                        this.loadSemanticModels();
                })
                .catch(ignore => {})
                .finally(()=>{
                    button.toggleAttr("disabled", false);
                });
        });
    }

    renderTable(id: string, models: SemanticModel[]) {

        let unopenedModels = models.filter(model => (this.dialog.openDocIds.indexOf(Doc.getId(DocType.semanticModel, model)) == -1));

        if (!unopenedModels.length) {
            this.renderError(this.listElement, i18n(strings.errorDatasetsEmptyListing));
            return;
        }

        if (this.table) {
            this.table.setData(unopenedModels);
        } else {

            this.table = new Tabulator(`#${id}`, {
                //renderVerticalBuffer: 500,
                maxHeight: "100%",
                layout: "fitColumns",
                //initialFilter: model => this.unsupportedFilter(model),
                initialSort:[
                    {column: "name", dir: "asc"}, 
                ],
                rowFormatter: row => {
                    try { //Bypass calc rows
                        if ((<any>row)._row && (<any>row)._row.type == "calc") return;
                        const model = <SemanticModel>row.getData();
                        if (model.connectionMode != SemanticModelConnectionMode.Supported) {
                            let element = row.getElement();
                            element.classList.add("row-disabled");
                        }
                    }catch(ignore){}
                },
                columns: [
                    { 
                        //field: "Icon", 
                        title: "", 
                        hozAlign:"center", 
                        resizable: false, 
                        width: 40,
                        cssClass: "column-icon",
                        formatter: (cell) => {

                            const model = <SemanticModel>cell.getData();

                            let icon = (model.connectionMode == SemanticModelConnectionMode.Supported ? "dataset" : "alert");
                            // The string key is errorDatasetConnection followed by the host's SemanticModelConnectionMode name
                            let tooltip = (model.connectionMode != SemanticModelConnectionMode.Supported ? i18n((<any>strings)[`errorDatasetConnection${model.connectionMode}`]) : "");

                            return `<div class="icon-${icon}" title="${tooltip}"></div>`;
                        }, 
                        sorter: (a, b, aRow, bRow, column, dir, sorterParams) => {
                            const modelA = <SemanticModel>aRow.getData();
                            const modelB = <SemanticModel>bRow.getData();
                            a = `${modelA.connectionMode == SemanticModelConnectionMode.Supported ? "_" : ""}${modelA.name}`;
                            b = `${modelB.connectionMode == SemanticModelConnectionMode.Supported ? "_" : ""}${modelB.name}`;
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
                            let model = <SemanticModel>cell.getData();
                            return (model.endorsement == SemanticModelEndorsement.None ? '' : `<span class="endorsement-badge icon-${model.endorsement.toLowerCase()}">${model.endorsement}</span>`);
                        },
                        sorter: (a, b, aRow, bRow, column, dir, sorterParams) => {
                            const modelA = <SemanticModel>aRow.getData();
                            const modelB = <SemanticModel>bRow.getData();
                            a = `${(modelA.endorsement == SemanticModelEndorsement.None ? "zzz": modelA.endorsement)}_${modelA.name}`;
                            b = `${(modelB.endorsement == SemanticModelEndorsement.None ? "zzz": modelB.endorsement)}_${modelB.name}`;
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
                data: unopenedModels
            });

            this.table.on("rowClick", (e, row) => {

                this.deselectRows();
                
                let model = <SemanticModel>row.getData();
                this.dialog.data.doc = new Doc(model.name, DocType.semanticModel, model);
            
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
            if (this.table)
                this.table.redraw(true);
        }, 0);
    }
    
    applyFilters() {

        if (this.table) {
            this.table.clearFilter();

            //this.table.addFilter(model => this.unsupportedFilter(model));

            if (this.searchBox.value)
                this.table.addFilter("name", "like", sanitizeHtml(this.searchBox.value, { allowedTags: [], allowedAttributes: {}}));
        }
    }

    /*unsupportedFilter(model: SemanticModel) {
        if (model.connectionMode != SemanticModelConnectionMode.Supported && !this.showUnsupported)
            return false;
        return true;
    }*/

    loadSemanticModels() { 

        let loader = new Loader(this.listElement, false);

        host.listSemanticModels()
            .then(models => {
                let tableId = Utils.DOM.uniqueId();

                let html = `
                    ${models.length ? `
                        <div class="toolbar">
                            <div class="search">
                                <input type="search" placeholder="${i18n(strings.searchDatasetPlaceholder)}">
                            </div>

                            <div class="refresh ctrl icon-refresh" title="${i18n(strings.refreshCtrlTitle)}"></div> 
                           
                        </div>
                    ` : ""}
                    <div id="${ tableId }"></div>
                `;
                /*
                    <div class="filters">
                        <label class="switch"><input type="checkbox" id="show-unsupported-datasets" ${this.showUnsupported ? "": "checked"}><span class="slider"></span></label> <label for="show-unsupported-datasets">${i18n(strings.hideUnsupportedCtrlTitle)}</label>
                    </div>
                */

                /*
                    
                */
                this.listElement.innerHTML = html;

                this.searchBox = <HTMLInputElement>_(".search input", this.element);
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

                _("#show-unsupported-datasets", this.element).addEventListener("change", e => {
                    e.preventDefault();
                    this.showUnsupported = !(<HTMLInputElement>e.currentTarget).checked;
                    this.applyFilters();
                });

                _(".refresh", this.element).addEventListener("click", e => {
                    e.preventDefault();
                    this.tableDestroy();
                    this.loadSemanticModels();
                });

                if (models.length) {
                    this.renderTable(tableId, models);
                } else {
                    this.renderError(this.listElement, i18n(strings.errorDatasetsEmptyListing));
                }
            })
            .catch((error: AppError) => {

                this.renderError(this.listElement, error.toString(), true, ()=>{
                    this.loadSemanticModels();
                }); 
            })
            .finally(() => {
                loader.remove();
            });
    }

    tableDestroy() {
        if (this.table) {
            this.table.destroy();
            this.table = null;
        }
    }

    destroy() {
        this.tableDestroy();
        super.destroy();
    }

}
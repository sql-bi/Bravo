/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { OptionStruct, OptionType, Renderer } from '../helpers/renderer';
import { Utils, _ } from '../helpers/utils';
import { host, logger, optionsController, telemetry } from '../main';
import { AppError, dateTemplateFileNotFoundProblem } from '../model/exceptions';
import { i18n } from '../model/i18n'; 
import { strings } from '../model/strings';
import { Tabulator } from 'tabulator-tables';
import { CustomDateTemplate, DateTemplateType, dateTemplateName, dateTemplateTypeName } from '../model/dates';
import { CreateDateTemplateRequest, CustomDateTemplatesResponse } from '../controllers/host';
import { Confirm } from './confirm';
import { DialogResponse } from './dialog';
import { CreateTemplate, CreateTemplateResponse } from './create-template';
import { ErrorAlert } from './error-alert';
import { Alert } from './alert';
import { HelpDialog } from './help-dialog';
import { help } from '../model/help';
import { showTemplatesNotice } from './templates-notice';

export class OptionsDialogDev {

    table: Tabulator;
    tableId: string;
    noticeElement: HTMLElement;
    templatesRequest: AbortController | null = null; // The request that is running, or the last one

    render(element: HTMLElement) {

        this.tableId = Utils.DOM.uniqueId();

        let optionsStruct: OptionStruct[] = [
            {
                option: "customTemplatesEnabled",
                lockedByPolicy: optionsController.optionIsPolicyLocked("customTemplatesEnabled"),
                icon: "template-dev",
                name: i18n(strings.optionDev),
                description: i18n(strings.optionDevDescription),
                type: OptionType.switch
            },
            {
                id: "dev-container",
                cssClass: "contains-tabulator",
                type: OptionType.custom,
                customHtml: ()=>`
                    <div class="templates-table">
                        <div id="${this.tableId}" class="table"></div>
                        <div class="templates-notice option-notice" hidden></div>
                        <div class="templates-ctrl">
                            <div class="button create-template">${i18n(strings.devTemplatesCreate)}</div>
                            <div class="browse-templates link">${i18n(strings.devTemplatesBrowse)}...</div>
                            <div class="ctrl help-templates icon-help solo"></div>
                        </div>
                    </div>
                `
            }
        ];

        optionsStruct.forEach(struct => {
            Renderer.Options.render(struct, element, optionsController);
        });

        this.noticeElement = _(".templates-notice", element);

        _(".create-template", element).addEventListener("click", e => {
            e.preventDefault();
            const dialog = new CreateTemplate();
            dialog.show().then((response: CreateTemplateResponse) => {
                if (response.action == "ok")
                    this.createTemplate(response.data);
            });
        });

        _(".browse-templates", element).addEventListener("click", e => {
            e.preventDefault();
            this.browseTemplate();
        });

        _(".help-templates", element).addEventListener("click", e => {
            e.preventDefault();
            new HelpDialog(help["templates"]);
        });

        element.addLiveEventListener("click", `#${this.tableId} .remove-template`, (e, el) => {
            this.removeTemplate(this.getTemplate(el));
        });

        element.addLiveEventListener("click", `#${this.tableId} .show-folder`, (e, el) => {
            this.openTemplateFolder(this.getTemplate(el));
        });

        element.addLiveEventListener("click", `#${this.tableId} .edit-template`, async (e, el) => {
            const template = this.getTemplate(el);
            el.toggleAttr("disabled", true);

            if (await this.editTemplate(template)) {
                setTimeout(()=>el.toggleAttr("disabled", false), 2000);
            } else {
                el.toggleAttr("disabled", false);
            }
        });

        this.initTable();
        this.loadTemplates();
    }

    destroy() {
        this.templatesRequest?.abort();
        this.table?.destroy();
        this.table = null;
    }

    getTemplate(rowItem: HTMLElement): CustomDateTemplate {
        return <CustomDateTemplate>this.table.getRow(<HTMLElement>rowItem.closest("[role=row]")).getData();
    }

    // Shows the templates that the host can read at once, and then the ones that take longer.
    async loadTemplates() {
        this.templatesRequest?.abort();
        const request = new AbortController();
        this.templatesRequest = request;

        try {
            const response = await host.getCustomDateTemplates(false, request.signal);
            this.showTemplates(response);
            if (!response.isComplete)
                this.showTemplates(await host.getCustomDateTemplates(true, request.signal));
        } catch (error) {
            if (!error.requestAborted)
                this.showError(error);
        }
    }

    showTemplates(response: CustomDateTemplatesResponse) {
        // The dialog was closed in the meantime.
        if (!this.table) return;

        this.table.setData(response.templates);
        this.table.redraw();

        showTemplatesNotice(this.noticeElement, response);
    }

    initTable() {

        this.table = new Tabulator(`#${this.tableId}`, {
        
            maxHeight: "100%",
            placeholder: i18n(strings.devTemplatesEmpty),
            layout: "fitColumns",
            columns: [
                { 
                    field: "name", 
                    resizable: true,
                    title: i18n(strings.devTemplatesColName),
                    formatter: (cell) => this.createNameElement(<CustomDateTemplate>cell.getData())
                },
                { 
                    field: "type", 
                    width: 100,
                    resizable: true,
                    title: i18n(strings.devTemplatesColType),
                    formatter: (cell) => dateTemplateTypeName((<CustomDateTemplate>cell.getData()).type)
                },
                { 
                    title: i18n(strings.devTemplatesColAction),
                    width: 150,
                    headerSort: false,
                    formatter: (cell) => {
                        const template = <CustomDateTemplate>cell.getData();
                        const hasFolder = (template.workspacePath || template.problem?.type != dateTemplateFileNotFoundProblem);
                        return `
                            <div class="actions-ctrl">
                                ${template.workspacePath ? `
                                    <span class="edit-template ctrl caption icon-edit" title="${i18n(strings.devTemplatesEditTitle)}">${i18n(strings.devTemplatesEdit)}</span>
                                ` : ""}
                                ${template.type == DateTemplateType.User ? `
                                    ${hasFolder ? `
                                        <span class="show-folder ctrl icon-folder-open solo" title="${i18n(strings.devShowInFolder)}"></span>
                                    ` : ""}
                                    <span class="remove-template ctrl icon-trash solo" title="${i18n(strings.devTemplatesRemove)}"></span>
                                ` : ""}
                            </div>
                        `;
                    }
                }
            ],
            data: [],
            rowFormatter: row => {
                const element = row.getElement();
                element.classList.add("row-inactive");
            },
        });
        
    }

    // The name and the paths come from files that somebody else may have written, so add them as text.
    createNameElement(template: CustomDateTemplate): HTMLElement {
        const element = document.createElement("span");
        element.textContent = dateTemplateName(template.name);

        if (template.problem) {
            const error = AppError.InitFromProblem(template.problem);
            element.classList.add("not-available");
            element.title = [error.message, error.details].filter(text => text).join("\n");
        } else {
            const icon = (template.workspacePath ? "project" : (template.type == DateTemplateType.Organization ? "org" : "user"));
            element.classList.add(`icon-template-${icon}`);
            element.title = template.workspacePath ?? template.path ?? "";
        }

        return element;
    }

    // Updates the table, and the Manage Dates pages that are open.
    onTemplatesChanged() {
        this.loadTemplates();
        optionsController.trigger("customDateTemplates.change");
    }

    showError(error: AppError) {
        const alert = new ErrorAlert(error, i18n(strings.error));
        alert.show();
        try { logger.logError(error); } catch(ignore) {}
    }

    /**
     * Create a template dev workspace
     */ 
    async createTemplate(data: CreateDateTemplateRequest) {
        try {
            const template = await host.createDateTemplate(data);
            if (!template) return;

            telemetry.track("Templates: Create");
            this.onTemplatesChanged();
            this.editTemplate(template);

        } catch (error) {
            this.showError(error);
        }
    }

    /**
     * Edit an existing template
     */ 
    async editTemplate(template: CustomDateTemplate) {
        const response = <DialogResponse>await this.showVSCodeDialog();
        const ok = (response.action == "ok");
        if (ok) {
            host.openCustomDateTemplateWorkspace(template)
                .catch((error: AppError) => {
                    this.showError(error);
                    // The workspace may be gone.
                    this.loadTemplates();
                });
        }

        telemetry.track("Templates: Edit");

        return ok;
    }

    /**
     * Load an existing template
     */ 
    async browseTemplate() {
        try {
            const template = await host.addCustomDateTemplate();
            if (!template) return;

            telemetry.track("Templates: Load");
            this.onTemplatesChanged();

        } catch (error) {
            this.showError(error);
        }
    }

    async removeTemplate(template: CustomDateTemplate) {
        const dialog = new Confirm("remove-template");
        const answer = dialog.show(i18n(strings.devTemplateRemoveConfirmation, { template: "" }));
        // i18n removes whatever looks like a tag, so add the name as text.
        _(".content b", dialog.element).textContent = dateTemplateName(template.name);
        if ((<DialogResponse>await answer).action != "ok") return;

        try {
            await host.removeCustomDateTemplate(template);
            this.onTemplatesChanged();
        } catch (error) {
            this.showError(error);
        }
    }

    /**
     * Show Open with Visual Studio Code 
     */ 
    showVSCodeDialog() {

        const dialog = new Alert("vscode", i18n(strings.devTemplatesVSCodeTitle), i18n(strings.dialogContinue), true);
        let html = `
            <img src="images/vscode.svg">
            ${i18n(strings.devTemplatesVSCodeMessage, { extension: i18n(strings.appExtensionName) })}
            <ol>
                <li><span class="link" href="https://code.visualstudio.com/">${i18n(strings.devTemplatesVSCodeDownload)}</span></li>
                <li><span class="link" href="https://marketplace.visualstudio.com/items?itemName=sqlbi.bravo-template-editor">${i18n(strings.devTemplatesVSCodeExtensionDownload, { extension: i18n(strings.appExtensionName) })}</span></li>
            </ol>
        `;
        return dialog.show(html);
    }

    /**
     * Open template folder
     */ 
    async openTemplateFolder(template: CustomDateTemplate) {
        try {
            await host.openCustomDateTemplateFolder(template);
        } catch (error) {
            this.showError(error);
            // The template may be gone too.
            this.loadTemplates();
        }
    }
}
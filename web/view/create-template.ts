/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { CreateDateTemplateRequest } from '../controllers/host';
import { _ } from '../helpers/utils';
import { host, logger } from '../main';
import { builtInDateTemplateName } from '../model/dates';
import { AppError } from '../model/exceptions';
import { i18n } from '../model/i18n';
import { strings } from '../model/strings';
import { Dialog } from './dialog';

export interface CreateTemplateResponse {
    action: string
    data: CreateDateTemplateRequest
}

export class CreateTemplate extends Dialog {

    okButton: HTMLElement;
    templateModelElement: HTMLSelectElement;
    templateNameElement: HTMLInputElement;

    data: CreateDateTemplateRequest = {
        name: "",
        baseTemplateId: ""
    };

    constructor() {

        super("create-template", document.body, i18n(strings.devCreateTemplateTitle), [
            { name: i18n(strings.devCreateTemplateDialogOk), action: "ok", disabled: true },
            { name: i18n(strings.dialogCancel), action: "cancel", className: "button-alt" } 
        ]);

        const html = `
            <p class="form-section">
                <label>${i18n(strings.devCreateTemplateLabelName)}</label>
                <input type="text" class="template-name wide">
            </p>
            <p class="form-section">
                <label>${i18n(strings.devCreateTemplateLabelModel)}</label>
                <select class="template-model wide"></select>
            </p>
            <p class="form-desc">
                ${i18n(strings.devCreateTemplateNotes)}
            </p>
        `;
        this.body.insertAdjacentHTML("beforeend", html);

        this.okButton = _(".button[data-action=ok]", this.element);

        this.templateNameElement = <HTMLInputElement>_(".template-name", this.body);
        ["keyup", "paste"].forEach(event => {
            this.templateNameElement.addEventListener(event, e => {
                this.data.name = (<HTMLInputElement>e.target).value;
                if (this.checkOk()) {
                    if ((<KeyboardEvent>e).key == "Enter")
                        this.trigger("action", "ok");
                }
            });
        });

        this.templateNameElement.focus();

        this.templateModelElement = <HTMLSelectElement>_(".template-model", this.body);
        this.templateModelElement.addEventListener("change", e => {
            this.data.baseTemplateId = (<HTMLSelectElement>e.target).value;
        });
        this.loadTemplates();

        this.checkOk();
    }

    async loadTemplates() {
        try {
            const templates = await host.getDateTemplates();
            templates.forEach(template => {
                this.templateModelElement.add(new Option(builtInDateTemplateName(template.name), template.id));
            });
            this.data.baseTemplateId = this.templateModelElement.value;
            this.checkOk();
        } catch (error) {
            try { logger.logError(<AppError>error); } catch(ignore) {}
        }
    }

    checkOk() {
        const ok = (this.data.baseTemplateId != "" && this.data.name.trim() != "");
        this.okButton.toggleAttr("disabled", !ok);
        return ok;
    }

}
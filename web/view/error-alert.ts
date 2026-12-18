/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { Html, html } from '../helpers/html';
import { Utils, _ } from '../helpers/utils';
import { app } from '../main';
import { AppError, AppErrorType } from '../model/exceptions';
import { i18n, i18nText } from '../model/i18n';
import { strings } from '../model/strings';
import { Dialog } from './dialog';


export class ErrorAlert extends Dialog {

    error: AppError;
    
    constructor(error: AppError, title?: string | Html) {
        super("error", document.body, title ? title : html`${i18n(strings.errorTitle)}${error.code && error.type == AppErrorType.Managed ? ` (${error.code})` : "" }`, [
            { name: i18n(strings.dialogOK), action: "cancel", className: "button-alt" },
        ], "icon-alert");

        this.error = error;
    }

    show() {
        const markup = html`
            <p class="message">
                ${this.error.message}
            </p>

            ${Utils.Obj.isString(this.error.details) ? html`
                <div class="details">
                    <div class="details-label">${i18n(strings.errorDetails)}</div>
                    <div class="details-text"></div>
                </div>
            ` : ""}

            <p class="context">
                ${i18n(strings.version)}: ${app.currentVersion.toString()}
                ${this.error.traceId ? html`<br> ${i18n(strings.traceId)}: ${this.error.traceId}` : ""}
            </p>

            <p><span class="copy-error link">${i18n(strings.copyErrorDetails)}</span></p>
        `;
        this.body.append(markup.toFragment());

        // The details are the technical message of the error's cause, so they're shown as text, never as markup.
        if (Utils.Obj.isString(this.error.details))
            _(".details-text", this.body).textContent = this.error.details;

        _(".copy-error", this.element).addEventListener("click", e =>{
            e.preventDefault();
            navigator.clipboard.writeText(this.error.toString(true, true, true, true));

            let ctrl = <HTMLElement>e.currentTarget;
            ctrl.innerText = i18nText(strings.copiedErrorDetails);
            window.setTimeout(() => {
                ctrl.innerText = i18nText(strings.copyErrorDetails);
            }, 1500);
        });

        return super.show();
    }

}
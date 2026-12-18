/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/
import { Html, html } from '../helpers/html';
import { Utils, _ } from '../helpers/utils';
import { i18n, i18nText } from '../model/i18n';
import { strings } from '../model/strings';
import { Connect } from './connect';

export class ConnectMenuItem {

    element: HTMLElement;
    dialog: Connect;

    constructor(dialog: Connect) {
        this.dialog = dialog;
    }

    render(element: HTMLElement) {
        this.element = element;
    }

    renderError(element: HTMLElement, message: string | Html, copy = false, retry?: () => void) {

        if (!this.element) return;
        
        const retryId = Utils.DOM.uniqueId();

        element.replaceChildren(html`
            <div class="notice">
                <div>
                    <p>${message}</p>
                    ${ copy ? html`
                        <p><span class="copy-error link">${i18n(strings.copyErrorDetails)}</span></p>
                    ` : ""}
                    ${ retry ? html`
                        <div id="${retryId}" class="button button-alt">${i18n(strings.errorRetry)}</div>
                    ` : ""}
                </div>
            </div>
        `.toFragment());

        if (retry) {
            _(`#${retryId}`, element).addEventListener("click", e => {
                e.preventDefault();
                retry();
            }); 
        }
        if (copy) {
            _(".copy-error", element).addEventListener("click", e =>{
                e.preventDefault();
                navigator.clipboard.writeText(message.toString());

                let ctrl = <HTMLElement>e.currentTarget;
                ctrl.innerText = i18nText(strings.copiedErrorDetails);
                window.setTimeout(() => {
                    ctrl.innerText = i18nText(strings.copyErrorDetails);
                }, 1500);
            });
        }
        this.dialog.okButton.toggleAttr("disabled", true);
    }

    destroy() {
        this.dialog = null;
        this.element = null;
    }
}
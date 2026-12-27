/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/
import { Utils, _ } from '../helpers/utils';
import { i18n } from '../model/i18n'; 
import { strings } from '../model/strings';
import { Connect } from './connect';
import { CopyError } from './copy-error';

export class ConnectMenuItem {

    element: HTMLElement;
    dialog: Connect;

    constructor(dialog: Connect) {
        this.dialog = dialog;
    }

    render(element: HTMLElement) {
        this.element = element;
    }

    renderError(element: HTMLElement, message: string, copy = false, retry?: () => void) {

        if (!this.element) return;
        
        const retryId = Utils.DOM.uniqueId();

        element.innerHTML = `
            <div class="notice">
                <div>
                    <p>${message}</p>
                    ${ copy ? `
                        <p>${CopyError.html()}</p>
                    ` : ""}
                    ${ retry ? `
                        <div id="${retryId}" class="button button-alt">${i18n(strings.errorRetry)}</div>
                    ` : ""}
                </div>
            </div>
        `;

        if (retry) {
            _(`#${retryId}`, element).addEventListener("click", e => {
                e.preventDefault();
                retry();
            }); 
        }
        if (copy) {
            CopyError.listen(element, message);
        }
        this.dialog.okButton.toggleAttr("disabled", true);
    }

    destroy() {
        this.dialog = null;
        this.element = null;
    }
}
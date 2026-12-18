/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { _, __ } from '../helpers/utils';
import { optionsController } from '../main';
import { Html, html } from '../helpers/html';
import { i18n } from '../model/i18n';
import { strings } from '../model/strings';
import { View } from './view';

export interface DialogButton {
    name: string | Html
    action: string
    className?: string
    disabled?: boolean
}
export interface DialogResponse {
    action: string
    data: any
}


export class Dialog extends View {

    body;
    data = {};

    get canShow() {
        return (optionsController.options.customOptions.alerts[this.id] !== false);
    }

    constructor(id: string, container: HTMLElement, title: string | Html, buttons: DialogButton[], iconClass = "", neverShowAgain = false, showX: "auto" | boolean = "auto") {

        super(`dialog-${id}`, container);
        if (!this.canShow) this.element.toggle(false);

        this.element.classList.add("dialog");

        const markup = html`
            <div class="dialog-back"></div>
            <div class="dialog-front">
                ${title || iconClass || showX == true ? html`
                    <header>
                        <h1${iconClass ? html` class="${iconClass}"` : ""}>${title ? title : ""}</h1>
                        <div class="ctrl-close ctrl icon-close solo"></div>
                    </header>
                ` : "" }
                <div class="content"></div>
                <footer>
                    ${neverShowAgain ? html`
                        <div class="never-show-again">
                            <label><input type="checkbox" class="remember"> ${i18n(strings.dialogNeverShowAgain)}</label>
                        </div>
                    ` : ""} 
                    ${buttons.map((button: DialogButton) => html`
                        <div class="button ${button.className ? button.className : ""}" data-action="${button.action}" ${button.disabled ? "disabled" : ""}>
                            ${button.name}
                        </div>
                    `)}
                </footer>
            </div>
        `;
        
        this.element.append(markup.toFragment());
        this.body = _(".content", this.element);

        __("footer .button", this.element).forEach((button: HTMLElement) => {

            button.addEventListener("click", e => {
                e.preventDefault();
                if ((<HTMLElement>e.currentTarget).hasAttribute("disabled")) return;

                this.trigger("action", button.dataset.action);
            });
        });
        
        _(".ctrl-close", this.element).addEventListener("click", e => {
            e.preventDefault();
            this.trigger("action", "cancel");
        });

        _(".remember", this.element).addEventListener("change", e => {
            e.preventDefault();
            const element = <HTMLInputElement>e.target;
            optionsController.options.customOptions.alerts[this.id] = !element.checked;
            optionsController.save();
        });
        
        // Catch ESC key
        /*document.addEventListener("keydown", e => {
            if (e.which === 27 && this.isOpen) {
                this.trigger("action", "cancel");
            }
        });*/
    }

    show() {
        return new Promise((resolve, reject) => {
            if (this.canShow) {
                this.on("action", (action: string) => {
                    this.onAction(action, resolve, reject);
                });
            } else {
                this.onAction("ok", resolve, reject);
            }
        });
    }

    hide() {
        this.element.classList.add("out");
    }

    destroy() {
        this.hide();

        setTimeout(() => {
            this.element.parentElement.removeChild(this.element);
            super.destroy();
        }, 300);   
    }

    onAction(action: string, resolve: any, reject: any) {
        this.destroy();
        resolve(<DialogResponse>{ action: action, data: this.data  });
    }
}
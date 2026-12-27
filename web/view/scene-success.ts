/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { _ } from '../helpers/utils';
import { i18n } from '../model/i18n'; 
import { strings } from '../model/strings';
import { Scene } from './scene';

export class SuccessScene extends Scene {
    
    onDismiss: ()=>void;
    message: string;
    warnings: string[]; // Problems that the operation has caused, if any

    constructor(id: string, container: HTMLElement, message: string, onDismiss: ()=>void, warnings: string[] = []) {
        super(id, container, "");
        this.message = message;
        this.onDismiss = onDismiss;
        this.warnings = warnings;
        this.render();
    }

    render() {
        super.render();
        
        let html = `
            <div class="success">

                <div class="success-message">
                    <div class="icon ${this.warnings.length ? "icon-alert" : "icon-completed"} big"></div>
                    <p>${this.message}</p>
                    <ul class="warnings"></ul>
                </div>
                <div class="scene-action">
                    <div class="dismiss button">${i18n(strings.doneCtrlTitle)}</div>
                </div>
            </div>
        `;

        this.element.insertAdjacentHTML("beforeend", html);

        const warnings = _(".warnings", this.element);
        for (const warning of this.warnings) {
            const item = document.createElement("li");
            item.textContent = warning;
            warnings.append(item);
        }

        _(".dismiss", this.element).addEventListener("click", e => {
            e.preventDefault();

            // This button can appear under the pointer in the middle of a double click on the one that led here.
            if (e.detail > 1) return;

            this.onDismiss();
        });
    }
}
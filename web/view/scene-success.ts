/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { Html, html } from '../helpers/html';
import { _ } from '../helpers/utils';
import { i18n } from '../model/i18n'; 
import { strings } from '../model/strings';
import { Scene } from './scene';

export class SuccessScene extends Scene {
    
    onDismiss: ()=>void;
    message: string | Html;

    constructor(id: string, container: HTMLElement, message: string | Html, onDismiss: ()=>void) {
        super(id, container, "");
        this.message = message;
        this.onDismiss = onDismiss;
        this.render();
    }

    render() {
        super.render();
        
        const markup = html`
            <div class="success">

                <div class="success-message">
                    <div class="icon icon-completed big"></div>
                    <p>${this.message}</p>
                </div>
                <div class="scene-action">
                    <div class="dismiss button">${i18n(strings.doneCtrlTitle)}</div>
                </div>
            </div>
        `;

        this.element.append(markup.toFragment());

        _(".dismiss", this.element).addEventListener("click", e => {
            e.preventDefault();
            this.onDismiss();
        });
    }
}
/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/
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

    destroy() {
        this.dialog = null;
        this.element = null;
    }
}
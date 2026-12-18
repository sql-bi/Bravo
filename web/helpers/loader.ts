/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { html } from './html';
import { _ } from './utils';

export class Loader {
    
    container: Element;

    constructor(container: Element, append = true, solo = true, manual = false) {
        this.container = container;
        this.add(append, solo, manual);
    }

    add(append = true, solo = true, manual = false) {
        if (append)
            this.container.append(Loader.html(solo, manual).toFragment());
        else
            this.container.replaceChildren(Loader.html(solo, manual).toFragment());
    }

    remove() {
        let element = _(".loader", this.container);
        if (!element.empty)
            element.remove();
    }

    setProgress(progress: number) {
        
        let element = _(".loader", this.container);
        const progresses = [
            0, 5, 12, 25, 37, 50, 62, 75, 87, 100
        ];
        let matchProgress = 0;
        let percProgress = (progress * 100);
        for (let i = 0; i < progresses.length; i++) {
            if (progresses[i] > percProgress) break;
            matchProgress = progresses[i];
            element.classList.remove(`p${matchProgress}`);
        }
        
        element.classList.add(`p${matchProgress}`);
    }

    static html(solo = true, manual = false, speed = 0|1|2|3|5|20) {
        return html`<div class="loader${solo ? " solo" : ""}${manual ? " manual p0" : ""}${speed ? ` s${speed}` : ""}"></div>`;
    }
}
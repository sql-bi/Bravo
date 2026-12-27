/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { _ } from '../helpers/utils';
import { i18n } from '../model/i18n';
import { strings } from '../model/strings';

export class CopyError {

    static html(): string {
        return `<span class="copy-error link">${i18n(strings.copyErrorDetails)}</span>`;
    }

    // Makes the link in a container copy a text, and tells the user that it did.
    static listen(container: HTMLElement, text: string) {
        _(".copy-error", container).addEventListener("click", e => {
            e.preventDefault();
            navigator.clipboard.writeText(text);

            const link = <HTMLElement>e.currentTarget;
            link.innerText = i18n(strings.copiedErrorDetails);
            window.setTimeout(() => {
                link.innerText = i18n(strings.copyErrorDetails);
            }, 1500);
        });
    }
}

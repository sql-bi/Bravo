/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { findLocale } from '../model/i18n';
import { strings } from '../model/strings';

export interface StartFailureOptions {
    /** The language tag of the texts of the page. The default is `navigator.language`, the language of the browser. */
    language?: string
    /** The function that reloads the page. The default calls `document.location.reload()`. */
    reload?: () => void
}

/**
 * Shows an error page in place of the app when the page cannot start. At that point the app does not exist, and
 * the user options, which select the language, are not available. The texts are therefore in the language of the
 * browser, or in English when the locale of that language has no translation of a text. Below the heading, the
 * page shows the error message as the code produced it, and a button that reloads the page.
 */
export function showStartFailure(container: Element, error: unknown, options: StartFailureOptions = {}) {

    const locale = findLocale(options.language ?? navigator.language);
    const english = findLocale("en");
    const text = (key: strings) => locale.strings[key] ?? english.strings[key];
    const reload = options.reload ?? (() => document.location.reload());

    const title = document.createElement("h1");
    title.textContent = text(strings.errorStart);

    // textContent, not innerHTML: the text is an error message, not one of the strings of the app, and it must not
    // be interpreted as markup
    const detail = document.createElement("p");
    detail.className = "detail";
    detail.textContent = (error instanceof Error ? error.message : String(error));

    const retry = document.createElement("button");
    retry.type = "button";
    retry.className = "button";
    retry.textContent = text(strings.errorRetry);
    retry.addEventListener("click", () => reload());

    const failure = document.createElement("div");
    failure.className = "start-failure";
    failure.append(title, detail, retry);

    container.replaceChildren(failure);
}

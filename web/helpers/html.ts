/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

/**
 * Markup that Bravo wrote: an html template, whose values are all encoded, or a localized string.
 */
export class Html {

    private readonly markup: string;

    private constructor(markup: string) {
        this.markup = markup;
    }

    /**
     * Only the html tag and i18n() call this: any other string can carry data.
     */
    static trusted(markup: string) {
        return new Html(markup);
    }

    toString() {
        return this.markup;
    }

    toFragment() {
        const template = document.createElement("template");
        // Only the html tag and i18n() create Html, and both encode the values they put into it.
        // eslint-disable-next-line no-unsanitized/property
        template.innerHTML = this.markup;
        return template.content;
    }
}

/**
 * Builds markup from a template, encoding every value that isn't Html already. The items of an array are encoded and
 * added one after the other.
 */
export function html(strings: TemplateStringsArray, ...values: unknown[]) {
    let markup = strings[0];
    values.forEach((value, index) => {
        markup += encodeHtml(value) + strings[index + 1];
    });
    return Html.trusted(markup);
}

/**
 * Encodes a value as text for element content or a quoted attribute. Html goes in as it is.
 */
export function encodeHtml(value: unknown): string {
    if (value instanceof Html)
        return value.toString();

    if (Array.isArray(value))
        return value.map(item => encodeHtml(item)).join("");

    if (value === null || value === undefined)
        return "";

    return String(value)
        .replace(/&/g, "&amp;")
        .replace(/</g, "&lt;")
        .replace(/>/g, "&gt;")
        .replace(/"/g, "&quot;")
        .replace(/'/g, "&#39;");
}

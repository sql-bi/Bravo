/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { beforeEach, describe, expect, it, vi } from 'vitest';

vi.mock("../../main", async () => (await import("../main-mock")).createMainMock());

import en from '../../model/i18n/en';
import it_ from '../../model/i18n/it';
import { strings } from '../../model/strings';
import { showStartFailure } from '../../view/start-failure';

describe("a page that cannot start", () => {

    let root: HTMLElement;

    beforeEach(() => {
        document.body.innerHTML = `<div class="root"><div id="main-pane">what was built before the failure</div></div>`;
        root = document.querySelector(".root");
    });

    it("says so instead of whatever was there", () => {
        showStartFailure(root, new Error("The host did not answer."), { language: "en-US" });

        expect(root.children).toHaveLength(1);
        expect(root.querySelector("h1").textContent).toBe(en.strings[strings.errorStart]);
    });

    it("uses the browser language where it has a translation, and English where it doesn't", () => {
        showStartFailure(root, new Error("The host did not answer."), { language: "it-IT" });

        // The Italian locale has no translation for errorStart, so the heading is in English. It does have a
        // translation for errorRetry, the button text.
        expect(root.querySelector("h1").textContent).toBe(it_.strings[strings.errorStart] ?? en.strings[strings.errorStart]);
        expect(root.querySelector("button").textContent).toBe(it_.strings[strings.errorRetry]);
        expect(it_.strings[strings.errorRetry]).not.toBe(en.strings[strings.errorRetry]);
    });

    it("uses English for a browser language it doesn't have", () => {
        showStartFailure(root, new Error("The host did not answer."), { language: "xx-YY" });

        expect(root.querySelector("button").textContent).toBe(en.strings[strings.errorRetry]);
    });

    it("uses the browser language when no other is given", () => {
        vi.stubGlobal("navigator", { language: "it-IT" });

        showStartFailure(root, new Error("The host did not answer."));

        expect(root.querySelector("button").textContent).toBe(it_.strings[strings.errorRetry]);
    });

    it("shows what went wrong below, in the error's own words", () => {
        showStartFailure(root, new Error("The page was not given the address and the token of the host (window.bravoHost)."), { language: "en" });

        expect(root.querySelector(".detail").textContent).toBe("The page was not given the address and the token of the host (window.bravoHost).");
    });

    it("shows a message that looks like markup as text", () => {
        showStartFailure(root, new Error(`<img src="x" onerror="alert(1)">`), { language: "en" });

        expect(root.querySelector("img")).toBeNull();
        expect(root.querySelector(".detail").textContent).toBe(`<img src="x" onerror="alert(1)">`);
    });

    it("shows what was thrown even when it isn't an Error", () => {
        showStartFailure(root, "A text that was thrown.", { language: "en" });

        expect(root.querySelector(".detail").textContent).toBe("A text that was thrown.");
    });

    it("reloads the page when the user asks, and not before", () => {
        const reload = vi.fn();
        showStartFailure(root, new Error("The host did not answer."), { language: "en", reload: reload });
        expect(reload).not.toHaveBeenCalled();

        root.querySelector("button").click();

        expect(reload).toHaveBeenCalledTimes(1);
    });
});

/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { beforeEach, describe, expect, it, vi } from 'vitest';

vi.mock("../../main", async () => (await import("../main-mock")).createMainMock());

import { ThemeChangeArg, ThemeController } from '../../controllers/theme';
import { Theme } from '../../generated/bravo';
import { optionsController } from '../../main';

describe("ThemeController", () => {

    // The listener that ThemeController adds for prefers-color-scheme changes. In the main window, the host
    // sets that color scheme from the user's theme.
    let schemeListener: (event: { matches: boolean }) => void;

    function tellColorScheme(dark: boolean) {
        vi.stubGlobal("matchMedia", (query: string) => ({
            matches: dark,
            media: query,
            addEventListener: (_: string, listener: (event: { matches: boolean }) => void) => { schemeListener = listener; }
        }));
    }

    function create(theme: Theme) {
        optionsController.options.theme = theme;
        return new ThemeController();
    }

    beforeEach(() => {
        document.body.className = "";
        schemeListener = undefined;
        vi.mocked(optionsController.update).mockReset();
        tellColorScheme(false);
    });

    it.each([
        [Theme.Dark, false, Theme.Dark],
        [Theme.Dark, true, Theme.Dark],
        [Theme.Light, true, Theme.Light],
        [Theme.Auto, true, Theme.Dark],
        [Theme.Auto, false, Theme.Light],
    ])("with the %s theme and a dark device color scheme: %s, applies the %s theme", (theme, deviceIsDark, applied) => {
        tellColorScheme(deviceIsDark);

        const controller = create(theme);

        expect(controller.appliedTheme).toBe(applied);
        expect(document.body.classList.contains("dark")).toBe(applied == Theme.Dark);
    });

    it("follows the device color scheme when the user hasn't chosen a theme", () => {
        const controller = create(Theme.Auto);

        schemeListener({ matches: true });

        expect(controller.isDark).toBe(true);
        expect(document.body.classList.contains("dark")).toBe(true);
    });

    it("keeps the user's theme when the device color scheme changes", () => {
        const controller = create(Theme.Light);

        schemeListener({ matches: true });

        expect(controller.isLight).toBe(true);
        expect(document.body.classList.contains("dark")).toBe(false);
    });

    it("saves the chosen theme by name and notifies listeners", () => {
        const controller = create(Theme.Light);
        const changes: ThemeChangeArg[] = [];
        controller.on("change", (change: ThemeChangeArg) => changes.push(change));

        controller.change(Theme.Dark);

        expect(optionsController.update).toHaveBeenCalledWith("theme", "Dark");
        expect(changes).toEqual([{ theme: "Dark", appliedTheme: "Dark" }]);
        expect(document.body.classList.contains("dark")).toBe(true);
    });

    it("leaves a page that has no theme unchanged", () => {
        document.body.className = "no-theme";

        create(Theme.Dark);

        expect(document.body.classList.contains("dark")).toBe(false);
    });
});

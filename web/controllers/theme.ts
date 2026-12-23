/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { Dispatchable } from '../helpers/dispatchable';
import { host, optionsController, telemetry } from '../main';

export enum ThemeType {
    Auto = "auto",
    Light = "light",
    Dark = "dark",
}

export interface ThemeChangeArg {
    theme: ThemeType,
    appliedTheme: ThemeType.Dark | ThemeType.Light
}
export class ThemeController extends Dispatchable {
    
    theme;
    deviceTheme;
    
    get appliedTheme() {
        if (this.theme == ThemeType.Auto) {
            return this.deviceTheme;
        } else {
            return this.theme;
        }
    }

    /**
     * Apply the theme stored for this tab: the one in the page's address or, after a reload, the last one applied. The
     * page needs it before the options arrive.
     */
    static ApplyStoredTheme() {
        const theme = sessionStorage.getItem("bravo-theme");
        const isDark = (theme == ThemeType.Dark
            || (theme != ThemeType.Light && window.matchMedia("(prefers-color-scheme: dark)").matches));

        document.body.classList.toggle("dark", isDark);
    }

    get isDark() {
        return this.appliedTheme == ThemeType.Dark;
    }
    get isLight() {
        return this.appliedTheme == ThemeType.Light;
    }
    
    constructor() {
        super();
        
        this.theme = optionsController.options.theme;

        if (window.matchMedia) {
            const mediaQuery = window.matchMedia("(prefers-color-scheme: dark)");

            this.deviceTheme = (mediaQuery.matches ? ThemeType.Dark : ThemeType.Light);

            mediaQuery.addEventListener("change", e => {
                this.deviceTheme = (e.matches ? ThemeType.Dark : ThemeType.Light);
                this.apply();
            });
        } else {
            this.deviceTheme = ThemeType.Light;
        }

        optionsController.on("theme.change", (changedOptions: any) => {

            host.changeTheme(changedOptions.theme);
            this.apply(changedOptions.theme);

            telemetry.track("Theme", { theme: changedOptions.theme });
        });

        this.apply(this.theme);
    }

    change(theme: ThemeType) {
        optionsController.update("theme", theme);
        host.changeTheme(theme);
        this.apply(theme);

        telemetry.track("Theme", { theme: theme });
    }

    apply(theme?: ThemeType) {

        if (theme !== undefined)
            this.theme = theme;

        sessionStorage.setItem("bravo-theme", this.theme);

        this.trigger("change", <ThemeChangeArg>{ theme: this.theme, appliedTheme: this.appliedTheme });

        if (document.body.classList.contains("no-theme")) return;

        if (this.appliedTheme == ThemeType.Dark) {
            document.body.classList.add("dark");
        } else {
            document.body.classList.remove("dark");
        }
    }
}
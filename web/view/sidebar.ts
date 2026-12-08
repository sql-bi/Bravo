/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { auth, optionsController, telemetry, themeController } from "../main";
import { i18n } from '../model/i18n'; 
import { ThemeChangeArg } from '../controllers/theme';
import { Theme } from '../generated/bravo';
import { __, _, Dic } from '../helpers/utils';
import { strings } from '../model/strings';
import { View } from './view';
import { Account } from '../controllers/auth';
import { ContextMenu, ContextMenuItemType } from '../helpers/contextmenu';
import { PowerBISignin } from './powerbi-signin';
import { OptionsDialog } from './options-dialog';
export class Sidebar extends View {

    static DEFAULT_USER_PICTURE = "images/user.svg";

    items: Dic<string> = {};
    currentItem: string;
    collapsed = false;

    constructor(id: string, container: HTMLElement, items: Dic<string>, autoSelect = false) {
        super(id, container);

        this.items = items;

        let html = `
            <header>
                <div id="ctrl-burger" class="ctrl icon-menu solo" title="${i18n(strings.menuCtrlTitle)}"></div>
                <div class="logo hide-if-collapsed"><img src="images/bravo-shadows.svg" alt="${i18n(strings.appName)}"></div>
                <div class="spacer"></div>
            </header>
            <div class="side-menu">
                ${Object.keys(this.items).map(id => `
                    <div id="item-${id}" class="item">
                        <span class="selector"></span>
                        <span class="icon icon-${id}"></span>
                        <span class="name hide-if-collapsed">${this.items[id]}</span>
                    </div>
                `).join("")}
            </div>
            <footer>
                <div id="ctrl-options" class="ctrl icon-options solo" title="${i18n(strings.settingsCtrlTitle)}"></div>

                <div id="ctrl-theme" class="ctrl icon-theme-${optionsController.options.theme.toLowerCase()} solo hide-if-collapsed" title="${i18n(strings.themeCtrlTitle)}" data-theme="${optionsController.options.theme}"></div>

                <img id="ctrl-user" class="ctrl hide-if-collapsed" title="${i18n(strings.signInCtrlTitle)}" src="${ Sidebar.DEFAULT_USER_PICTURE }">

            </footer>
        `;
        this.element.insertAdjacentHTML("beforeend", html);

        // Auto Select first item
        if (autoSelect) {
            for (let id in this.items) {
                this.select(id);
                break;
            }
        }
        
        // Apply the sidebarCollapsed option without saving the options, because the page has just read them from
        // the host
        this.applyCollapsed(optionsController.options.customOptions.sidebarCollapsed);

        this.listen();
    }

    listen() {

        __(`.side-menu .item`, this.element).forEach(div => {

            div.addEventListener("click", (e) => {
                e.preventDefault();
                e.stopPropagation();

                let el = (<HTMLElement>e.currentTarget);
                if (el.classList.contains("disabled")) return;

                this.select((<HTMLElement>e.currentTarget).id.replace("item-", ""));
            });
            div.addEventListener("dblclick", (e) => {
                e.preventDefault();
                e.stopPropagation();
                this.toggle();
            });
        });

        _("#ctrl-burger", this.element).addEventListener("click", e => {
            e.preventDefault();
            this.toggle();
        });

        _("#ctrl-user", this.element).addEventListener("click", e => {
            e.preventDefault();
            if (auth.signedIn) {

                new ContextMenu({
                    width: "auto",
                    items: [
                        { label: i18n(strings.signedInCtrlTitle, {name: auth.accountName}), cssIcon: "icon-user", type: ContextMenuItemType.label},
                        { label: "-", type: ContextMenuItemType.separator },
                        { label: i18n(strings.signOut), onClick: () => { auth.signOut(); } },
                    ]
                }, e);
                
            } else {
                let signinDialog = new PowerBISignin();
                signinDialog.show();
            }
        });

        auth.on(["signedIn", "pictureUpdated"], (account: Account) => {
            this.changeProfilePicture(i18n(strings.signedInCtrlTitle, {name: auth.accountName}), account.picture);
        });

        auth.on("signedOut", () => {
            this.changeProfilePicture(i18n(strings.signInCtrlTitle));
        });

        _("#ctrl-options", this.element).addEventListener("click", e => {
            e.preventDefault();
            this.showOptions();
        });

        _("#ctrl-theme", this.element).addEventListener("click", e => {
            e.preventDefault();
            let el = (<HTMLElement>e.currentTarget);

            let newTheme = <Theme>el.dataset.theme;
            if (newTheme == Theme.Light) {
                newTheme = Theme.Dark;
            } else if (newTheme == Theme.Dark) {
                newTheme = Theme.Auto;
            } else {
                newTheme = Theme.Light;
            }

            themeController.change(newTheme);
        });

        themeController.on("change", (arg: ThemeChangeArg) => {

            let el = _("#ctrl-theme");
            el.dataset.theme = arg.theme;

            Object.values(Theme).forEach(theme => {
                const name = theme.toLowerCase();
                if (theme == arg.theme)
                    el.classList.add(`icon-theme-${name}`);
                else
                    el.classList.remove(`icon-theme-${name}`);
            });
        });
    }

    // Opens the options dialog on `section`, or on its first section when `section` is absent
    showOptions(section?: string) {
        telemetry.trackPage("Options");
        let optionsDialog = new OptionsDialog();
        optionsDialog
            .show(section)
            .finally(()=>{
                telemetry.trackPreviousPage();
            });
    }

    changeProfilePicture(title: string, picture?: string) {
        const el = _("#ctrl-user", this.element);
        el.setAttribute("title", title);
        el.setAttribute("src", picture ? picture : Sidebar.DEFAULT_USER_PICTURE);
        if (picture)
            el.classList.add("photo");
        else
            el.classList.remove("photo");
            
    }
 
    select(id: string) {
        if (this.currentItem == id) return;

        // Apply selection
        __(`.side-menu .item`, this.element).forEach((div: HTMLElement) => {
            if (div.id == `item-${id}`) {
                div.classList.add("selected");
            } else {
                div.classList.remove("selected");
            }
        });

        this.currentItem = id;
        this.trigger("change", this.currentItem);
    }

    toggleDisable(id: string, disable: boolean) {
        __(`.side-menu .item`, this.element).forEach((div: HTMLElement) => {
            if (id == "*" || div.id == `item-${id}`) {
                div.toggleClass("disabled", disable);
            }
        });
    }

    toggleInactive(id: string, inactive: boolean) {
        __(`.side-menu .item`, this.element).forEach((div: HTMLElement) => {
            if (id == "*" || div.id == `item-${id}`) {
                div.toggleClass("inactive", inactive);
            }
        });
    }

    disableAll() {
        this.toggleDisable("*", true);
    }

    enableAll() {
        this.toggleDisable("*", false);
    }

    disactivateAll() {
        this.toggleInactive("*", true);
    }

    resetInitialState() {
        this.toggleInactive("*", false);
        this.toggleDisable("*", true);
        this.currentItem = null;
    }

    toggle(collapse = !this.collapsed) {

        this.applyCollapsed(collapse);
        if (collapse)
            telemetry.track("Collapse Sidebar");

        optionsController.update("customOptions.sidebarCollapsed", collapse);
    }

    applyCollapsed(collapse: boolean) {

        let root = _("#main-pane");
        if (collapse) {
            this.element.classList.add("collapsed");
            root.classList.remove("has-sidebar");
        } else {
            this.element.classList.remove("collapsed");
            root.classList.add("has-sidebar");
        }
        this.collapsed = collapse;
    }
    
}
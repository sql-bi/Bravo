/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { AppVersion } from '../controllers/app';
import { Loader } from '../helpers/loader';
import {  _, __ } from '../helpers/utils';
import { app, logger, optionsController, themeController } from '../main';
import { AppError, AppErrorType } from '../model/exceptions';
import { i18n } from '../model/i18n'; 
import { strings } from '../model/strings';

export class OptionsDialogAbout {

    updateStatusDiv: HTMLElement;

    get canChangeCheckForUpdates() {
        return !optionsController.optionIsPolicyLocked("updateCheckEnabled");
    }

    // False only when the UpdateCheckEnabled policy disables the update check, because the host would return the
    // UpdateCheckDisabled error for every check. When only the user option is off, the user can still check here.
    get canCheckForUpdates() {
        return (this.canChangeCheckForUpdates || optionsController.getOption("updateCheckEnabled"));
    }

    render(element: HTMLElement) {

        let html = `
            <div class="cols">
                <div class="col coll">
                    <img src="images/bravo-shadows.svg">
                </div>
                <div class="col colr">
                    <h2>${i18n(strings.appName)}</h2>
                    <div class="version">
                        <span class="display-version">${i18n(strings.appVersion, { version: app.currentVersion.info.version})}</span>
                        <span class="ctrl copy-version icon-copy" title="${i18n(strings.copy)}"></span>
                    </div>
                    ${this.canCheckForUpdates ? `<div class="update-status list"></div>` : ""}
                    <div class="auto-check-option">
                        <label><input type="checkbox" ${optionsController.getOption("updateCheckEnabled") ? " checked" : ""} ${!this.canChangeCheckForUpdates ? "disabled" : ""}>  &nbsp;${i18n(strings.optionCheckForUpdates)}</label>
                    </div>
                    ${!this.canChangeCheckForUpdates ? `
                        <div class="policy-notice">
                            ${i18n(strings.optionPolicyNotice)}
                        </div>
                    ` : ""}
                </div>
            </div>
            <div class="sqlbi">
                <div><img src="images/sqlbi.svg" class="light-logo"><img src="images/sqlbi-invert.svg" class="dark-logo"></div>
                <div>
                    ${i18n(strings.sqlbiPayoff)} &nbsp; 
                    <span class="link" href="https://www.sqlbi.com">www.sqlbi.com</span>
                    
                    <div class="copyright">
                        ${new Date().getFullYear()} &copy; SQLBI Corp. ${i18n(strings.copyright)}
                    </div>
                </div>
            </div>
        `;
        element.insertAdjacentHTML("beforeend", html);
        this.updateStatusDiv = _(".update-status", element);

        _(".copy-version", element).addEventListener("click", e => {
            e.preventDefault();
            navigator.clipboard.writeText(app.currentVersion.toString());
        });

        _(".auto-check-option input", element).addEventListener("change", e => {
            if (!this.canChangeCheckForUpdates) return;

            let el = <HTMLInputElement>e.currentTarget;
            optionsController.update("updateCheckEnabled", el.checked);
        });

        this.checkForUpdates();
    }

    checkForUpdates() {
        if (!this.canCheckForUpdates) return;

        // The web UI doesn't download anything itself. The download button and the release notes link are elements
        // with an href attribute, so the click handler that App registers for such elements opens the URL in the
        // default browser through host.navigateTo.
        const statusHtml = (newVersion: AppVersion) => 
            newVersion ? `
                <div>
                    <div class="pending-update">${i18n(strings.appUpdateAvailable, { version: newVersion.toString() })}</div>
                    <span class="button" href="${newVersion.info.downloadAddress}">${i18n(strings.appUpdateDownload)}</span> &nbsp; 
                    <span class="link" href="${newVersion.info.releaseNotesAddress}">${i18n(strings.appUpdateChangelog)}</span>
                </div>
            ` : `
                <div class="up-to-date">${i18n(strings.appUpToDate)}</div>
            `;

        if (!app.newVersion) {

            this.updateStatusDiv.innerHTML = Loader.html(false, false, 5);
            
            app.checkForUpdates()
                .then(newVersion => {
                    this.updateStatusDiv.innerHTML = statusHtml(newVersion);
                })
                .catch((error: AppError) => {

                    // A Managed error has a known error code, and its message is the localized text for that
                    // code, such as the text saying that the proxy server requires credentials. Any other error is
                    // shown with the generic text
                    const text = (error.type == AppErrorType.Managed ? error.message : i18n(strings.errorCheckForUpdates));
                    this.updateStatusDiv.innerHTML = `<div class="notice">${text}</div>`;
 
                    try { logger.logError(error); } catch(ignore) {}
                });
        } else {
            this.updateStatusDiv.innerHTML = statusHtml(app.newVersion);
        }
    }
}
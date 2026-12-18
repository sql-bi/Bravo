/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { AppVersion } from '../controllers/app';
import { html } from '../helpers/html';
import { Loader } from '../helpers/loader';
import {  _, __ } from '../helpers/utils';
import { app, logger, optionsController, themeController } from '../main';
import { AppError } from '../model/exceptions';
import { i18n } from '../model/i18n'; 
import { strings } from '../model/strings';

export class OptionsDialogAbout {

    updateStatusDiv: HTMLElement;

    get canChangeCheckForUpdates() {
        return !optionsController.optionIsPolicyLocked("updateCheckEnabled");
    }

    get canCheckForUpdates() {
        return (this.canChangeCheckForUpdates || optionsController.getOption("updateCheckEnabled"));
    }

    render(element: HTMLElement) {

        const markup = html`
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
                    ${this.canCheckForUpdates ? html`<div class="update-status list"></div>` : ""}
                    <div class="auto-check-option">
                        <label><input type="checkbox" ${optionsController.getOption("updateCheckEnabled") ? " checked" : ""} ${!this.canChangeCheckForUpdates ? "disabled" : ""}>  &nbsp;${i18n(strings.optionCheckForUpdates)}</label>
                    </div>
                    ${!this.canChangeCheckForUpdates ? html`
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
        element.append(markup.toFragment());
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

        const statusHtml = (newVersion: AppVersion) => 
            newVersion ? html`
                <div>
                    <div class="pending-update">${i18n(strings.appUpdateAvailable, { version: newVersion.toString() })}</div>
                    <span class="button" href="${newVersion.info.downloadUrl}" target="downloader">${i18n(strings.appUpdateDownload)}</span> &nbsp; 
                    <span class="link" href="${newVersion.info.changelogUrl}">${i18n(strings.appUpdateChangelog)}</span>
                </div>
            ` : html`
                <div class="up-to-date">${i18n(strings.appUpToDate)}</div>
            `;

        if (!app.newVersion) {

            this.updateStatusDiv.replaceChildren(Loader.html(false, false, 5).toFragment());
            
            app.checkForUpdates()
                .then(newVersion => {
                    this.updateStatusDiv.replaceChildren(statusHtml(newVersion).toFragment());
                })
                .catch((error: AppError) => {

                    this.updateStatusDiv.replaceChildren(html`<div class="notice">${i18n(strings.errorCheckForUpdates)}</div>`.toFragment());
 
                    try { logger.logError(error); } catch(ignore) {}
                });
        } else {
            this.updateStatusDiv.replaceChildren(statusHtml(app.newVersion).toFragment());
        }
    }
}
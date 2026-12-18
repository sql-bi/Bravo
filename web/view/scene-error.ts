/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { AppError, AppErrorType } from '../model/exceptions';
import { html } from '../helpers/html';
import { Utils, _ } from '../helpers/utils';
import { i18n, i18nText } from '../model/i18n';
import { strings } from '../model/strings';
import { BackableScene } from './scene-back';
import { app, logger } from '../main';
import { Logger } from '../controllers/logger';

export class ErrorScene extends BackableScene {

    onRetry: ()=>void;
    error: AppError;

    constructor(id: string, container: HTMLElement, error: AppError, onBack?: (()=>void) | boolean, onRetry?: ()=>void) {
        super(id, container, "", onBack);
        
        this.element.classList.add("error-scene");
        this.error = error;
        this.onRetry = onRetry;
        this.render();
    }
    
    render() {
        super.render();

        // Before the app has started there is no version to show, and the diagnostics pane and the links don't
        // work.
        let context: string[] = [];
        if (app)
            context.push(`${i18nText(strings.version)}: ${app.currentVersion.toString()}`);
        if (this.error.traceId)
            context.push(`${i18nText(strings.traceId)}: ${this.error.traceId}`);

        const markup = html`
            <div class="error">
                <div class="icon icon-alert"></div>

                <h1>${i18n(strings.errorTitle)}${this.error.code ? ` (${this.error.type != AppErrorType.Managed ? "HTTP/" : ""}${this.error.code})` : "" }</h1>

                <p class="message">
                    ${this.error.message}
                </p>

                ${Utils.Obj.isString(this.error.details) ? html`
                    <div class="details">
                        <div class="details-label">${i18n(strings.errorDetails)}</div>
                        <div class="details-text"></div>
                    </div>
                ` : ""}

                <p class="context">
                    ${context.join(" - ")}
                </p>

                <p>
                    <span class="copy-error link">${i18n(strings.copyErrorDetails)}</span>
                    ${ app ? html`
                     &nbsp;&nbsp;&nbsp;
                    <span class="show-diagnostics link">${i18n(strings.showDiagnosticPane)}</span>
                     &nbsp;&nbsp;&nbsp;
                    <span class="link create-issue" href="${Logger.GithubIssueUrl(this.error.toString(true, false, false), this.error.traceId ? `${ i18nText(strings.traceId) }: ${this.error.traceId}` : "")}">${i18n(strings.createIssue)}</span>
                    ` : "" }
                </p>
            
                ${ this.onRetry ? html`
                    <p><div class="retry-call button button-alt">${i18n(strings.errorRetry)}</div></p>
                ` : "" }
            </div>
        `;

        this.element.append(markup.toFragment());

        // The details are the technical message of the error's cause, so they're shown as text, never as markup.
        if (Utils.Obj.isString(this.error.details))
            _(".details-text", this.element).textContent = this.error.details;

        _(".copy-error", this.element).addEventListener("click", e =>{
            e.preventDefault();
            navigator.clipboard.writeText(this.error.toString(true, true, true, true));

            let ctrl = <HTMLElement>e.currentTarget;
            ctrl.innerText = i18nText(strings.copiedErrorDetails);
            window.setTimeout(() => {
                ctrl.innerText = i18nText(strings.copyErrorDetails);
            }, 1500);
        });

        if (app) {
            _(".show-diagnostics", this.element).addEventListener("click", e =>{
                e.preventDefault();
                app.toggleDiagnostics(true);
            });
        }

        if (this.onRetry){
            _(".retry-call", this.element).addEventListener("click", e => {
                e.preventDefault();
                this.onRetry();
            });
        }

        try { logger.logError(this.error); } catch(ignore) {}
    }

}
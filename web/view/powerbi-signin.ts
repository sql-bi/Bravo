/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { _ } from '../helpers/utils';
import { auth, host, logger } from '../main';
import { strings } from '../model/strings';
import { Dialog } from './dialog';
import { i18n } from '../model/i18n';
import { SignInRequest } from '../controllers/auth';
import { AppError } from '../model/exceptions';


export class PowerBISignin extends Dialog {

    data: SignInRequest;

    emailInput: HTMLInputElement;
    signInButton: HTMLElement;
    envListContainer: HTMLElement;
    errorContainer: HTMLElement;
    lastCheckedEmail: string;

    checkTimeout: number;

    constructor() {
        const cachedAccount = auth.getCachedAccount();

        super("power-bi-signin", document.body, i18n(strings.powerBiSigninTitle), [
            { name: i18n(strings.signInCtrlTitle), action: "signin", disabled: (!cachedAccount), className: "signin-do" },
        ], "icon-powerbi");

        let html = `
            <p>${i18n(strings.powerBiSigninDescription)}</p>
            <input class="signin-email" type="email" placeholder="${i18n(strings.emailAddressPlaceholder)}" value="${cachedAccount ? cachedAccount.userPrincipalName : ""}">
            <div class="env-list"></div>
            <div class="signin-error"></div>
        `;
        this.body.insertAdjacentHTML("beforeend", html);

        this.emailInput = <HTMLInputElement>_(".signin-email", this.element);
        if (!cachedAccount) this.emailInput.focus();
        this.signInButton = <HTMLElement>_(".signin-do", this.element);

        this.envListContainer = <HTMLElement>_(".env-list", this.element);
        this.errorContainer = <HTMLElement>_(".signin-error", this.element);

        if (cachedAccount) {
            this.data = {
                email: cachedAccount.userPrincipalName,
                environments: cachedAccount.environments,
                environmentName: cachedAccount.environmentName
            };
            this.renderEnvironments();
        }
        this.listen();
    }

    listen() {
        ["keyup", "paste"].forEach(event => {
            this.emailInput.addEventListener(event, e => {
                this.getEnvironments(this.emailInput.validity.valid ? this.emailInput.value.trim() : "");
            });
        });

        this.element.addLiveEventListener("change", ".signin-env", (e, element: HTMLSelectElement)=> {
            this.data.environmentName = element.value;
        });

    }

    getEnvironments(email: string) {
        if (this.lastCheckedEmail != email) {
            this.lastCheckedEmail = email;
            this.signInButton.toggleAttr("disabled", true);
            this.showError("");
            this.data = null;

            if (email != "") {
                this.envListContainer.innerHTML = `<span class="status">${i18n(strings.checking)}</span>`;

                window.clearTimeout(this.checkTimeout);
                this.checkTimeout = window.setTimeout(() => {

                    host.discoverServiceEnvironments(email)
                        .then(environments => {
                            if (environments && environments.length) {

                                this.data = {
                                    email: email,
                                    environments: environments,
                                    environmentName: environments[0].name
                                };

                                this.renderEnvironments();

                                this.signInButton.toggleAttr("disabled", false);

                            } else {
                                this.renderEnvironmentsError(i18n(strings.errorGetEnvironments));
                            }
                        })
                        .catch((error: AppError) => {
                            this.renderEnvironmentsError(i18n(strings.errorOperationFailedDetails));
                            try { logger.logError(error); } catch(ignore) {}
                        });

                }, 1000);
            } else {
                this.envListContainer.innerHTML = "";
            }   
        }
    }

    renderEnvironments() {
        let html = "";
        if (this.data.environments && this.data.environments.length > 1) {
            html = `    
                <select class="signin-env">
                    ${this.data.environments.map(environment => `
                        <option value="${environment.name}" ${environment.name == this.data.environmentName ? " selected": ""}>${environment.description}</option>
                    `).join("")}
                </select>
            `;
        }

        this.envListContainer.innerHTML = html;
    }

    // The has-error class makes the dialog taller to fit the message (dialog.less)
    showError(message: string) {
        this.errorContainer.innerText = message;
        this.element.classList.toggle("has-error", message != "");
    }

    // While the host signs in, the dialog shows its wait state and the button can't start a second sign-in
    setWaiting(waiting: boolean) {
        if (waiting)
            this.showError("");

        this.element.classList.toggle("wait", waiting);
        this.signInButton.toggleAttr("disabled", waiting);
    }

    renderEnvironmentsError(message: string) {
        this.envListContainer.innerHTML = `
            <span class="status">
                ${message}
            </span>
        `;
    }

    onAction(action: string, resolve: any, reject: any) {
        if (action == "signin") {
            this.setWaiting(true);

            auth.signIn(this.data)
                .then(signedIn => {

                    // If the user closed the sign-in window, stay in the dialog and show nothing
                    if (signedIn)
                        super.onAction(action, resolve, reject);
                    else
                        this.setWaiting(false);
                })
                .catch((error: AppError) => {

                    // An aborted request means that Cancel closed this dialog. For any other failure, show the
                    // message and the host's detail, which is in English and identifies the Microsoft Entra ID error
                    if (!error.requestAborted) {
                        this.showError([error.message, error.details].filter(text => text).join("\n"));
                        try { logger.logError(error); } catch(ignore) {}
                    }

                    this.setWaiting(false);
                });
        } else {
            if (action == "cancel" && this.element.classList.contains("wait"))
                host.abortSignIn();

            super.onAction(action, resolve, reject);
        }
    }

    

}
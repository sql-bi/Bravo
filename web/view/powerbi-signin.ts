/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { _ } from '../helpers/utils';
import { auth, host } from '../main';
import { AppError, accountNotFoundProblem } from '../model/exceptions';
import { i18n } from '../model/i18n';
import { CloudEnvironment } from '../model/pbi-cloud';
import { strings } from '../model/strings';
import { CopyError } from './copy-error';
import { Dialog, DialogResponse } from './dialog';

export class PowerBISignin extends Dialog {

    // How long the user has to stop typing before the page checks the address.
    static CHECK_DELAY = 1000;

    private static current: Promise<boolean> | null = null;

    private readonly emailInput: HTMLInputElement;
    private readonly signInButton: HTMLElement;
    private readonly status: HTMLElement;

    // The clouds of the address in the box. There are none until the check has succeeded.
    private clouds: CloudEnvironment[] = [];
    private cloudName: string;

    private checkTimeout: number;
    // The check or the sign-in that is in progress. They never overlap.
    private request: AbortController | null = null;

    // Asks the user to sign in, unless they already are. Concurrent callers share one dialog. Resolves to true if the
    // user is signed in.
    static open(): Promise<boolean> {
        PowerBISignin.current ??= PowerBISignin.openDialog().finally(() => PowerBISignin.current = null);

        return PowerBISignin.current;
    }

    private static async openDialog(): Promise<boolean> {
        // Ask the host first: the sign-in may have expired, or the network may have come back since Bravo started.
        await auth.restore();
        if (auth.signedIn) return true;

        const response = <DialogResponse>await new PowerBISignin().show();

        return response.action == "signin";
    }

    private constructor() {
        super("power-bi-signin", document.body, i18n(strings.powerBiSigninTitle), [
            { name: i18n(strings.signInCtrlTitle), action: "signin", disabled: true, className: "signin-do" },
        ], "icon-powerbi");

        this.body.insertAdjacentHTML("beforeend", `
            <p>${i18n(strings.powerBiSigninDescription)}</p>
            <input class="signin-email" type="email" placeholder="${i18n(strings.emailAddressPlaceholder)}">
            <div class="env-list"></div>
        `);
        this.emailInput = <HTMLInputElement>_(".signin-email", this.element);
        this.signInButton = <HTMLElement>_(".signin-do", this.element);
        this.status = <HTMLElement>_(".env-list", this.element);

        this.emailInput.addEventListener("input", () => this.onEmailChanged());

        if (auth.account) {
            this.emailInput.value = auth.account.email;
            this.showClouds(auth.account.clouds, auth.account.cloudName);
        } else {
            this.emailInput.focus();
        }
    }

    // Empty until the address is valid.
    private get email(): string {
        return this.emailInput.validity.valid ? this.emailInput.value : "";
    }

    onAction(action: string, resolve: any, reject: any) {
        if (action == "signin") {
            this.runSignIn().then(isSignedIn => {
                if (isSignedIn) super.onAction(action, resolve, reject);
            });
        } else {
            window.clearTimeout(this.checkTimeout);
            this.request?.abort();

            super.onAction(action, resolve, reject);
        }
    }

    private onEmailChanged() {
        window.clearTimeout(this.checkTimeout);
        this.request?.abort();
        this.clouds = [];
        this.signInButton.toggleAttr("disabled", true);
        this.status.textContent = "";

        if (this.email) {
            this.showChecking();
            this.checkTimeout = window.setTimeout(() => this.runCheck(), PowerBISignin.CHECK_DELAY);
        }
    }

    // Finds the clouds of the address in the box. A change of the address stops it.
    private async runCheck() {
        const check = this.request = new AbortController();
        this.showChecking();

        try {
            const clouds = await host.discoverClouds(this.email, check.signal);
            if (!check.signal.aborted) this.showClouds(clouds, clouds[0].name);
        } catch (error) {
            if (check.signal.aborted) return;

            this.showError(<AppError>error);
            // Unless the address is wrong, "Sign In" tries again.
            this.signInButton.toggleAttr("disabled", (<AppError>error).problemType == accountNotFoundProblem);
        }
    }

    private async runSignIn(): Promise<boolean> {
        this.signInButton.toggleAttr("disabled", true);
        if (!this.clouds.length) {
            await this.runCheck();
            // With more than one cloud, the user chooses first.
            if (this.clouds.length != 1) return false;
        }

        const signIn = this.request = new AbortController();
        this.toggleWait(true);
        // The error of the last attempt, if any. The list of clouds stays.
        _(".status", this.status).remove();
        try {
            return await auth.signIn(this.email, this.cloudName, signIn.signal);
        } catch (error) {
            if (!signIn.signal.aborted) this.showError(<AppError>error);
            return false;
        } finally {
            this.toggleWait(false);
        }
    }

    private toggleWait(wait: boolean) {
        this.element.classList.toggle("wait", wait);
        this.emailInput.disabled = wait;
        this.signInButton.toggleAttr("disabled", wait);
        _(".signin-env", this.element).toggleAttr("disabled", wait);
    }

    private showChecking() {
        this.status.innerHTML = `<span class="status">${i18n(strings.checking)}</span>`;
    }

    private showClouds(clouds: CloudEnvironment[], cloudName: string) {
        this.clouds = clouds;
        this.cloudName = cloudName;
        this.status.textContent = "";
        this.signInButton.toggleAttr("disabled", false);
        if (clouds.length < 2) return;

        const select = document.createElement("select");
        select.className = "signin-env";
        select.append(...clouds.map(cloud => new Option(cloud.description, cloud.name)));
        select.value = cloudName;
        select.addEventListener("change", () => this.cloudName = select.value);
        this.status.append(select);
    }

    private showError(error: AppError) {
        _(".status", this.status).remove();
        this.status.insertAdjacentHTML("beforeend", `
            <div class="status">
                <div class="message"></div>
                <div class="details"></div>
                ${error.details ? CopyError.html() : ""}
            </div>
        `);
        // The details are what Microsoft or the network says, so they're shown as text, never as markup.
        _(".message", this.status).textContent = error.message;
        _(".details", this.status).textContent = error.details ?? "";
        if (error.details)
            CopyError.listen(this.status, error.toString(true, true, true, true));
    }
}

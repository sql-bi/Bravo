/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { Dispatchable } from '../helpers/dispatchable';
import { host, telemetry } from '../main';
import { AppError } from '../model/exceptions';
import { CloudEnvironment } from '../model/pbi-cloud';
import { ErrorAlert } from '../view/error-alert';

// The user's Power BI account. If isSignedIn is false, Bravo only remembers it and the user has to sign in again.
export interface Account {
    email: string
    username: string
    cloudName: string
    clouds: CloudEnvironment[]
    isSignedIn: boolean
}

export class Auth extends Dispatchable {

    account: Account | null = null;
    avatar: string | null = null;

    private restoring: Promise<void> | null = null;

    get signedIn(): boolean {
        return !!this.account?.isSignedIn;
    }

    constructor() {
        super();

        this.restore().then(() => {
            if (this.account) telemetry.track("Sign In");
        });
    }

    // Gets the account from the host, which tries to renew the sign-in of the last run without asking the user. If the
    // service could not be reached, the next call tries again. Never rejects: without the account the page still works.
    restore(): Promise<void> {
        this.restoring ??= host.getAccount()
            .then(account => this.setAccount(account))
            .catch(ignore => {})
            .finally(() => this.restoring = null);

        return this.restoring;
    }

    // Returns false if the user cancels. If the sign-in fails, the current account stays.
    async signIn(email: string, cloudName: string, signal: AbortSignal): Promise<boolean> {
        telemetry.track("Sign In");

        const account = await host.signIn(email, cloudName, signal);
        if (!account) return false;

        this.setAccount(account);
        return true;
    }

    // Returns false if the host can't delete the account, which then stays signed in.
    async signOut(): Promise<boolean> {
        telemetry.track("Sign Out");

        try {
            await host.signOut();
        } catch (error) {
            new ErrorAlert(<AppError>error).show();
            return false;
        }

        this.setAccount(null);
        return true;
    }

    private setAccount(account: Account | null) {
        this.account = account;
        this.avatar = null;
        this.trigger(this.signedIn ? "signedIn" : "signedOut");
        if (this.signedIn) this.loadAvatar(account);
    }

    private async loadAvatar(account: Account) {
        const avatar = await host.getAccountPhoto().catch((): null => null);

        // Meanwhile, the user may have signed out or changed account.
        if (avatar && this.account == account) {
            this.avatar = avatar;
            this.trigger("avatarUpdated");
        }
    }
}

/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { ServiceEnvironmentDetails, SignedInAccountDetails } from '../generated/bravo';
import { Dispatchable } from '../helpers/dispatchable';
import { host, logger, telemetry } from '../main';
import { AppError } from '../model/exceptions';
import { CacheHelper } from './cache';

/** The user's choices in the sign-in dialog. */
export interface SignInRequest {
    email: string
    environmentName: string

    /** The Power BI environments that the host found for the email address. */
    environments: ServiceEnvironmentDetails[]
}

/**
 * The signed-in Power BI account as returned by the host, plus what the web UI adds: the sign-in environments
 * and the account picture as a data URL.
 */
export interface Account extends SignedInAccountDetails {
    environmentName: string
    environments: ServiceEnvironmentDetails[]
    picture?: string
}

/**
 * Tracks the signed-in Power BI account. The host holds the session while it runs. The web UI caches the last
 * account in local storage so that it can sign in silently at the next startup and prefill the sign-in dialog.
 */
export class Auth extends Dispatchable {

    cache: CacheHelper;
    account: Account = null;

    /**
     * Settles when the startup sign-in completes, whether or not an account signed in. Calls that need the
     * account wait for it; until then the host responds with SignInRequired.
     */
    startupSignIn: Promise<void>;

    get signedIn(): boolean {
        return (!!this.account);
    }

    /** The display name of the signed-in account, or its user principal name if it has no display name. */
    get accountName(): string {
        return (this.account ? (this.account.displayName ?? this.account.userPrincipalName) : "");
    }

    constructor() {
        super();

        this.cache = new CacheHelper("bravo-users");
        this.startupSignIn = this.signInCachedAccount();
    }

    /**
     * Silently signs in the cached account. If the sign-in needs user interaction or fails, for example when
     * offline, the user stays signed out and the account stays cached, so the sign-in dialog can prefill it.
     */
    private signInCachedAccount(): Promise<void> {

        const cached = this.getCachedAccount();
        if (!cached)
            return Promise.resolve();

        return host.signInSilently({ email: cached.userPrincipalName, environmentName: cached.environmentName })
            .then(account => {
                if (account)
                    this.setAccount(account, cached);
            })
            .catch((error: AppError) => {
                try { logger.logError(error); } catch (ignore) {}
            });
    }

    /**
     * Signs in the account. The host shows the sign-in window unless the account can sign in silently. Resolves
     * with false if the user closed the window, and rejects with the host's error.
     */
    signIn(request: SignInRequest): Promise<boolean> {

        telemetry.track("Sign In");

        return host.signIn({ email: request.email, environmentName: request.environmentName })
            .then(account => {
                if (!account)
                    return false;

                this.setAccount(account, request);
                return true;
            });
    }

    private setAccount(account: SignedInAccountDetails, request: { environmentName: string, environments: ServiceEnvironmentDetails[] }) {

        // Show the cached picture of the same account until the host returns the current one
        const cached = this.getCachedAccount();

        this.account = {
            ...account,
            environmentName: request.environmentName,
            environments: request.environments,
            picture: (cached && cached.id == account.id ? cached.picture : undefined)
        };
        this.cache.setItem("last", this.account);

        this.trigger("signedIn", this.account);
        this.loadPicture();
    }

    private loadPicture() {

        const account = this.account;

        host.getAccountPicture()
            .then(picture => {

                // Ignore the response if the user signed out or switched accounts in the meantime
                if (this.account !== account) return;

                account.picture = picture;
                this.cache.setItem("last", account);

                this.trigger("pictureUpdated", account);
            })
            .catch(ignore => {});
    }

    /**
     * Returns the cached account, or null if there is none. An entry saved by an earlier version of the web UI
     * has different members and can't be used to sign in, so it is ignored.
     */
    getCachedAccount(): Account {
        const account = this.cache.getItem<Account>("last");

        return (account && account.userPrincipalName && account.environmentName ? account : null);
    }

    removeCachedAccount() {
        this.cache.removeItem("last");
    }

    /**
     * Marks the user as signed out without calling the host. Call it when the host responds with SignInRequired
     * while the web UI still shows an account, for example because the host can no longer sign the account in
     * silently. The account stays cached.
     */
    markSignedOut() {
        if (!this.account) return;

        this.account = null;
        this.trigger("signedOut");
    }

    signOut() {
        telemetry.track("Sign Out");

        return host.signOut()
            .then(() => {
                this.removeCachedAccount();
                this.account = null;
                this.trigger("signedOut");
            })
            .catch((error: AppError) => {
                try { logger.logError(error); } catch (ignore) {}
            });
    }
}

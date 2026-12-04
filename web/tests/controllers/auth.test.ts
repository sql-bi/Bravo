/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { beforeEach, describe, expect, it, vi } from 'vitest';

// main.ts is mocked so that the web UI doesn't start. Auth gets a mock host whose sign-in results the test sets
vi.mock("../../main", async () => (await import("../main-mock")).createMainMock({
    host: { signIn: vi.fn(), signInSilently: vi.fn(), signOut: vi.fn(), getAccountPicture: vi.fn() }
}));

import { Account, Auth } from '../../controllers/auth';
import { host, logger } from '../../main';
import { AppError } from '../../model/exceptions';

const storageKey = "bravo-users";
const environments = [{ name: "GlobalCloud", description: "Power BI" }];
const hostAccount = { id: "account-id", userPrincipalName: "user@contoso.com", displayName: "Ada Lovelace" };
const signInRequest = { email: "user@contoso.com", environmentName: "GlobalCloud", environments: environments };
const cachedAccount = { ...hostAccount, environmentName: "GlobalCloud", environments: environments };
const picture = "data:image/png;base64,AAAA";

function cacheAccount(account: unknown) {
    localStorage.setItem(storageKey, JSON.stringify({ last: account }));
}

function readCachedAccount(): Account | undefined {
    return JSON.parse(localStorage.getItem(storageKey) ?? "{}").last;
}

function rejectionOf(call: Promise<unknown>): Promise<AppError> {
    return call.then(() => { throw new Error("The call did not fail."); }, error => error);
}

// Runs the handlers of promises that have already settled, such as the mock host's responses
async function flushPromises() {
    for (let i = 0; i < 10; i++)
        await Promise.resolve();
}

describe("Auth", () => {

    beforeEach(() => {
        localStorage.clear();
        vi.mocked(host.signIn).mockReset();
        vi.mocked(host.signInSilently).mockReset();
        vi.mocked(host.signOut).mockReset().mockResolvedValue(undefined);
        vi.mocked(host.getAccountPicture).mockReset().mockResolvedValue(undefined);
        vi.mocked(logger.logError).mockReset();
    });

    describe("at startup", () => {

        it("doesn't sign in when no account is cached", async () => {
            const auth = new Auth();
            await auth.startupSignIn;

            expect(host.signInSilently).not.toHaveBeenCalled();
            expect(auth.signedIn).toBe(false);
        });

        it("silently signs in the cached account in its last environment", async () => {
            cacheAccount(cachedAccount);
            vi.mocked(host.signInSilently).mockResolvedValue(hostAccount);

            const auth = new Auth();
            await auth.startupSignIn;

            expect(host.signInSilently).toHaveBeenCalledWith({ email: "user@contoso.com", environmentName: "GlobalCloud" });
            expect(host.signIn).not.toHaveBeenCalled();
            expect(auth.signedIn).toBe(true);
            expect(auth.accountName).toBe("Ada Lovelace");
        });

        it("stays signed out and keeps the cached account when the sign-in needs user interaction", async () => {
            cacheAccount(cachedAccount);
            vi.mocked(host.signInSilently).mockResolvedValue(undefined);

            const auth = new Auth();
            await auth.startupSignIn;

            expect(auth.signedIn).toBe(false);
            expect(auth.getCachedAccount().userPrincipalName).toBe("user@contoso.com");
        });

        it("stays signed out, logs the error and keeps the cached account when the sign-in fails", async () => {
            const failure = AppError.InitFromString("The server cannot be reached.");
            cacheAccount(cachedAccount);
            vi.mocked(host.signInSilently).mockRejectedValue(failure);

            const auth = new Auth();
            await auth.startupSignIn;

            expect(auth.signedIn).toBe(false);
            expect(logger.logError).toHaveBeenCalledWith(failure);
            expect(auth.getCachedAccount().userPrincipalName).toBe("user@contoso.com");
        });

        // An earlier version of the web UI cached accounts with different members
        it("ignores a cached account that has no user principal name or environment", async () => {
            cacheAccount({ id: "account-id", email: "user@contoso.com", username: "Ada Lovelace" });

            const auth = new Auth();
            await auth.startupSignIn;

            expect(host.signInSilently).not.toHaveBeenCalled();
            expect(auth.getCachedAccount()).toBeNull();
        });
    });

    describe("signIn", () => {

        it("sends the email address and the environment name, then caches the signed-in account", async () => {
            vi.mocked(host.signIn).mockResolvedValue(hostAccount);
            const auth = new Auth();
            const onSignedIn = vi.fn();
            auth.on("signedIn", onSignedIn);

            await auth.signIn(signInRequest);

            expect(host.signIn).toHaveBeenCalledWith({ email: "user@contoso.com", environmentName: "GlobalCloud" });
            expect(onSignedIn).toHaveBeenCalledOnce();
            expect(auth.account).toEqual(cachedAccount);
            expect(readCachedAccount()).toEqual(cachedAccount);
        });

        it("uses the user principal name as the account name when the account has no display name", async () => {
            vi.mocked(host.signIn).mockResolvedValue({ id: "account-id", userPrincipalName: "user@contoso.com" });
            const auth = new Auth();

            await auth.signIn(signInRequest);

            expect(auth.accountName).toBe("user@contoso.com");
        });

        it("resolves with false and signs nobody in when the user closes the sign-in window", async () => {
            vi.mocked(host.signIn).mockResolvedValue(undefined);
            const auth = new Auth();

            const signedIn = await auth.signIn(signInRequest);

            expect(signedIn).toBe(false);
            expect(auth.signedIn).toBe(false);
            expect(readCachedAccount()).toBeUndefined();
        });

        it("rejects with the host's error when the host fails", async () => {
            const failure = AppError.InitFromString("Microsoft Entra ID refused the sign-in.");
            vi.mocked(host.signIn).mockRejectedValue(failure);
            const auth = new Auth();

            const error = await rejectionOf(auth.signIn(signInRequest));

            expect(error).toBe(failure);
            expect(auth.signedIn).toBe(false);
        });

        it("loads the account picture, raises pictureUpdated and caches the picture", async () => {
            vi.mocked(host.signIn).mockResolvedValue(hostAccount);
            vi.mocked(host.getAccountPicture).mockResolvedValue(picture);
            const auth = new Auth();
            const onPictureUpdated = vi.fn();
            auth.on("pictureUpdated", onPictureUpdated);

            await auth.signIn(signInRequest);
            await flushPromises();

            expect(onPictureUpdated).toHaveBeenCalledOnce();
            expect(auth.account.picture).toBe(picture);
            expect(readCachedAccount()?.picture).toBe(picture);
        });

        it("shows the cached picture of the same account until the host returns the current one", async () => {
            cacheAccount({ ...cachedAccount, picture: picture });
            vi.mocked(host.signInSilently).mockResolvedValue(undefined);
            vi.mocked(host.signIn).mockResolvedValue(hostAccount);
            vi.mocked(host.getAccountPicture).mockReturnValue(new Promise(() => {}));
            const auth = new Auth();
            await auth.startupSignIn;

            await auth.signIn(signInRequest);

            expect(auth.account.picture).toBe(picture);
        });

        it("ignores a picture that arrives after the user has signed out", async () => {
            let resolvePicture: (picture: string) => void;
            vi.mocked(host.signIn).mockResolvedValue(hostAccount);
            vi.mocked(host.getAccountPicture).mockReturnValue(new Promise(resolve => { resolvePicture = resolve; }));
            const auth = new Auth();
            const onPictureUpdated = vi.fn();
            auth.on("pictureUpdated", onPictureUpdated);
            await auth.signIn(signInRequest);

            await auth.signOut();
            resolvePicture(picture);
            await flushPromises();

            expect(onPictureUpdated).not.toHaveBeenCalled();
            expect(readCachedAccount()).toBeUndefined();
        });
    });

    describe("signOut", () => {

        it("signs out of the host and removes the cached account", async () => {
            vi.mocked(host.signIn).mockResolvedValue(hostAccount);
            const auth = new Auth();
            const onSignedOut = vi.fn();
            auth.on("signedOut", onSignedOut);
            await auth.signIn(signInRequest);

            await auth.signOut();

            expect(host.signOut).toHaveBeenCalledOnce();
            expect(onSignedOut).toHaveBeenCalledOnce();
            expect(auth.signedIn).toBe(false);
            expect(readCachedAccount()).toBeUndefined();
        });

        it("stays signed in and logs the error when the host fails", async () => {
            const failure = AppError.InitFromString("A sign-in is in progress.");
            vi.mocked(host.signIn).mockResolvedValue(hostAccount);
            vi.mocked(host.signOut).mockRejectedValue(failure);
            const auth = new Auth();
            await auth.signIn(signInRequest);

            await auth.signOut();

            expect(auth.signedIn).toBe(true);
            expect(logger.logError).toHaveBeenCalledWith(failure);
        });
    });

    describe("markSignedOut", () => {

        it("raises signedOut and keeps the cached account for the next sign-in", async () => {
            vi.mocked(host.signIn).mockResolvedValue(hostAccount);
            const auth = new Auth();
            const onSignedOut = vi.fn();
            auth.on("signedOut", onSignedOut);
            await auth.signIn(signInRequest);

            auth.markSignedOut();

            expect(onSignedOut).toHaveBeenCalledOnce();
            expect(auth.signedIn).toBe(false);
            expect(auth.getCachedAccount().userPrincipalName).toBe("user@contoso.com");
        });
    });
});

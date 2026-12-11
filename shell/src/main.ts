import * as path from "node:path";
import { app, BrowserWindow, dialog, session, type Session } from "electron";
import type { BravoShell } from "./bravo-shell";
import { type Host, startHost } from "./host";

/**
 * Chooses the folder of Chromium's profile, which is possible only before the app is ready.
 */
function setUserDataPath(): void {
    // The tests give every run a folder of its own with this switch.
    const userDataPath = app.commandLine.getSwitchValue("user-data-dir");
    if (userDataPath) {
        app.setPath("userData", userDataPath);
    } else if (process.platform === "win32" && process.env.LOCALAPPDATA) {
        // Electron's default is in the roaming profile, which is no place for a browser's cache.
        app.setPath("userData", path.join(process.env.LOCALAPPDATA, "Bravo", "Electron"));
    }
}

async function openWindow(host: Host): Promise<void> {
    const origin = new URL(host.address).origin;
    const isHostUrl = (url: string) => URL.parse(url)?.origin === origin;

    // The session is in memory. The host's port changes at every start and the page's origin with it, so nothing
    // that the page stores could be read again.
    const pageSession = session.fromPartition("page");
    allowOnlyClipboard(pageSession, isHostUrl);

    const window = new BrowserWindow({
        webPreferences: {
            preload: path.join(__dirname, "preload.js"),
            session: pageSession,
        },
    });

    window.webContents.setWindowOpenHandler(() => ({ action: "deny" }));
    const stayOnHost = (event: { url: string; preventDefault(): void }) => {
        if (!isHostUrl(event.url)) {
            event.preventDefault();
        }
    };
    window.webContents.on("will-navigate", stayOnHost);
    window.webContents.on("will-redirect", stayOnHost);

    window.webContents.ipc.handle("getApiToken" satisfies keyof BravoShell, event => {
        const frame = event.senderFrame;
        if (frame === null || frame.parent !== null || !isHostUrl(frame.origin)) {
            throw new Error("The API token is only for the page that the host serves.");
        }

        return host.token;
    });

    await window.loadURL(origin);
}

/**
 * Denies every permission except the two that the page's copy and paste need. Without these handlers Electron
 * grants whatever a page asks for.
 */
function allowOnlyClipboard(pageSession: Session, isHostUrl: (url: string) => boolean): void {
    const isAllowed = (permission: string, url: string) =>
        (permission === "clipboard-read" || permission === "clipboard-sanitized-write") && isHostUrl(url);

    pageSession.setPermissionRequestHandler((_webContents, permission, callback, details) => {
        callback(isAllowed(permission, details.requestingUrl));
    });
    pageSession.setPermissionCheckHandler((_webContents, permission, requestingOrigin) => {
        return isAllowed(permission, requestingOrigin);
    });
}

let failed = false;

function fail(error: unknown): void {
    // The host's exit and a page that no longer loads can report the same failure.
    if (failed) {
        return;
    }

    failed = true;
    dialog.showErrorBox("Bravo for Power BI", error instanceof Error ? error.message : String(error));
    app.exit(1);
}

async function run(): Promise<void> {
    const [host] = await Promise.all([startHost(), app.whenReady()]);
    host.exited.then(() => app.quit(), fail);

    await openWindow(host);
}

app.enableSandbox();
setUserDataPath();
run().catch(fail);

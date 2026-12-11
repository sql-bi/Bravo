import { execFileSync } from "node:child_process";
import { once } from "node:events";
import { mkdtemp, rm } from "node:fs/promises";
import { tmpdir } from "node:os";
import * as path from "node:path";
import { _electron as electron, expect, test as base, type ElectronApplication, type Page } from "@playwright/test";
import type { BravoShell } from "../src/bravo-shell";

declare global {
    interface Window {
        bravoShell: BravoShell;
    }
}

interface Shell {
    app: ElectronApplication;
    window: Page;
    mainPid: number;
    hostPid: number;

    /** The exit code and the signal of the shell, once it has ended. */
    exited: Promise<unknown[]>;
}

// Starts the real shell, which starts the real host from the build output. Each test gets its own Chromium profile.
const test = base.extend<{ shell: Shell }>({
    shell: async ({}, use) => {
        const userDataPath = await mkdtemp(path.join(tmpdir(), "bravo-shell-"));
        const app = await electron.launch({
            args: [".", `--user-data-dir=${userDataPath}`],
            cwd: path.join(__dirname, ".."),
        });

        // On Windows Playwright starts Electron through a command shell, so the process it launched is not the
        // main process of the shell. That process still ends with the shell's exit code.
        const exited = once(app.process(), "exit");
        const mainPid = await app.evaluate(() => process.pid);

        const window = await app.firstWindow();
        await window.locator("#main-pane").waitFor();
        const hostPid = findHostPid(mainPid);

        await use({ app, window, mainPid, hostPid, exited });

        for (const pid of [mainPid, hostPid]) {
            if (isRunning(pid)) {
                process.kill(pid, "SIGKILL");
            }
        }
        await rm(userDataPath, { recursive: true, force: true, maxRetries: 10, retryDelay: 200 });
    },
});

function findHostPid(mainPid: number): number {
    const output = process.platform === "win32"
        ? execFileSync("powershell", [
            "-NoProfile",
            "-Command",
            `(Get-CimInstance Win32_Process -Filter "ParentProcessId = ${mainPid} AND Name = 'Bravo.Host.exe'").ProcessId`,
        ])
        : execFileSync("pgrep", ["-P", String(mainPid), "-x", "Bravo.Host"]);

    const hostPid = Number(output.toString().trim());
    if (!Number.isInteger(hostPid) || hostPid <= 0) {
        throw new Error(`The main process ${mainPid} has no host process.`);
    }

    return hostPid;
}

function isRunning(pid: number): boolean {
    try {
        process.kill(pid, 0);
        return true;
    } catch {
        return false;
    }
}

test("the window shows the home page that the host serves", async ({ shell }) => {
    await expect(shell.window.getByText("Attach to Power BI Desktop")).toBeVisible();

    // The token reaches the page through the preload script, never in the address.
    const address = new URL(shell.window.url());
    expect(address.pathname + address.search + address.hash).toBe("/");

    expect(await shell.window.evaluate(() => Object.keys(window.bravoShell))).toEqual(["getApiToken"]);
    expect(await shell.window.evaluate(() => [typeof require, typeof process])).toEqual(["undefined", "undefined"]);

    const consoleMessages = await shell.window.consoleMessages();
    expect(consoleMessages.filter(message => message.type() === "error")).toEqual([]);
    expect(await shell.window.pageErrors()).toEqual([]);
});

test("closing the window ends the shell and the host", async ({ shell }) => {
    await shell.app.evaluate(({ BrowserWindow }) => BrowserWindow.getAllWindows()[0].close()).catch(() => { });

    expect(await shell.exited).toEqual([0, null]);
    await expect.poll(() => isRunning(shell.hostPid)).toBe(false);
});

test("killing the main process of the shell leaves no host behind", async ({ shell }) => {
    process.kill(shell.mainPid, "SIGKILL");

    await expect.poll(() => isRunning(shell.hostPid)).toBe(false);
});

test("the shell exits when the host stops", async ({ shell }) => {
    // Playwright can't dismiss a native dialog, so the error box is replaced before it opens.
    await shell.app.evaluate(({ dialog }) => {
        dialog.showErrorBox = () => { };
    });

    process.kill(shell.hostPid, "SIGKILL");

    expect(await shell.exited).toEqual([1, null]);
});

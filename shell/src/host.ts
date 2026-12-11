import { type ChildProcess, spawn } from "node:child_process";
import * as path from "node:path";
import { createInterface } from "node:readline";
import type { Readable } from "node:stream";
import { app } from "electron";

const connectionTimeoutSeconds = 30;

export interface Host {
    readonly address: string;
    readonly token: string;

    /**
     * Settles when the host process ends: it resolves when the host was asked to stop, for example with Ctrl+C in
     * the terminal that both processes share, and rejects when the host failed.
     */
    readonly exited: Promise<void>;
}

/**
 * Starts the host and waits for its connection information. The shell never stops the host: the host stops by
 * itself when its standard input closes, which happens when the shell exits, however it exits.
 */
export async function startHost(): Promise<Host> {
    const args = ["--stop-on-stdin-close=true"];
    if (!app.isPackaged) {
        args.push("--environment=Development");
    }

    const host = spawn(getHostPath(), args, {
        // A packaged shell has no console to show the host's log.
        stdio: ["pipe", "pipe", app.isPackaged ? "ignore" : "inherit"],
        windowsHide: true,
    });

    const exited = waitForExit(host);
    const connection = await Promise.race([
        readConnection(host.stdout),
        exited.then(() => {
            throw new Error("The host stopped before it reported its address.");
        }),
    ]);

    return { ...connection, exited };
}

function getHostPath(): string {
    const fileName = process.platform === "win32" ? "Bravo.Host.exe" : "Bravo.Host";
    if (app.isPackaged) {
        // scripts/package.mts copies the published host into this folder.
        return path.join(process.resourcesPath, "host", fileName);
    }

    return path.resolve(__dirname, "../../artifacts/bin/Bravo.Host/debug", fileName);
}

function waitForExit(host: ChildProcess): Promise<void> {
    return new Promise((resolve, reject) => {
        host.once("error", error => reject(new Error(`The host could not be started. ${error.message}`)));
        host.once("exit", code => {
            if (code === 0) {
                resolve();
            } else {
                reject(new Error(`The host stopped unexpectedly, with exit code ${code}.`));
            }
        });
    });
}

/**
 * Reads the one line that the host writes to standard output once it is listening. The line holds the token, so
 * no error message quotes it.
 */
function readConnection(output: Readable): Promise<{ address: string; token: string }> {
    return new Promise((resolve, reject) => {
        const timeout = setTimeout(
            () => reject(new Error(`The host did not report its address within ${connectionTimeoutSeconds} seconds.`)),
            connectionTimeoutSeconds * 1000);

        createInterface({ input: output }).once("line", line => {
            clearTimeout(timeout);

            try {
                const { address, token } = JSON.parse(line);
                if (typeof address === "string" && typeof token === "string") {
                    resolve({ address, token });
                    return;
                }
            } catch {
                // Not JSON: reported below.
            }

            reject(new Error("The host reported its address in an unexpected format."));
        });
    });
}

/**
 * What the shell does for the page. The preload script exposes it as `window.bravoShell`, and in a browser the page
 * supplies its own fallback for every function. A function belongs here only if it needs the window or the desktop.
 */
export interface BravoShell {
    getApiToken(): Promise<string | null>;
}

import { reg, whoami } from './windows-tools';

// How a test's WebView2 control gets the --remote-debugging-port browser argument, which opens the Chrome
// DevTools Protocol port that Playwright attaches to (https://playwright.dev/docs/webview2). The WebView2
// runtime reads the argument itself when the application creates the WebView2 environment. The application has
// no option that opens the port, not even in a development build. The tests run the application as it's built,
// and no application code can open a debugging port. The tests don't set a user data folder either, because
// the application creates it in its data folder, which the fixture sets with --dev-data-folder.
//
// A process that isn't elevated gets the argument from the WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS environment
// variable. An elevated process ignores the WEBVIEW2_* variables and honors the machine policies under
// HKEY_LOCAL_MACHINE
// (https://learn.microsoft.com/microsoft-edge/webview2/concepts/security#for-an-elevated-host-app-use-appropriate-override-flags).
// A GitHub-hosted Windows runner runs every process elevated, as an administrator with UAC disabled
// (https://docs.github.com/en/actions/reference/runners/github-hosted-runners). There, and only there, the
// fixture writes the same argument as the AdditionalBrowserArguments machine policy for Bravo.exe, and deletes
// it after each test. On any other machine, an elevated run fails, and nothing is written under
// HKEY_LOCAL_MACHINE.

/**
 * The browser argument that every test uses. With port 0, the browser process chooses a free port and writes it
 * to the DevToolsActivePort file (readDevToolsPort in bravo.ts). A test can add arguments after it.
 */
const browserArguments = '--remote-debugging-port=0';

const argumentsKey = 'HKLM\\SOFTWARE\\Policies\\Microsoft\\Edge\\WebView2\\AdditionalBrowserArguments';

/**
 * The registry value name, which is the executable that the policy applies to. It's never "*", which would apply
 * the policy to every WebView2 application on the machine.
 */
const valueName = 'Bravo.exe';

export interface WebViewSettings {

    /** A description, for the run output, of where the WebView2 control gets the argument from. */
    readonly source: string

    /**
     * Makes the argument, followed by `added`, available to the next Bravo.exe process, and returns the
     * environment variables to start that process with.
     */
    give(added?: string[]): Promise<NodeJS.ProcessEnv>

    /** Deletes what `give` wrote, even after a `give` that failed partway. */
    takeBack(): Promise<void>
}

class EnvironmentVariables implements WebViewSettings {

    readonly source = 'the environment variable WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS';

    async give(added?: string[]) {
        return { WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS: allArguments(added) };
    }

    async takeBack() { }
}

class MachinePolicies implements WebViewSettings {

    readonly source = `the AdditionalBrowserArguments machine policy for ${valueName}, because the process is elevated on a GitHub Actions runner`;

    /** True from `give` until `takeBack` if `give` found no value for Bravo.exe and may have written its own. */
    private given = false;

    async give(added?: string[]) {
        if (await readPolicy() !== undefined)
            throw new Error(`The policy key ${argumentsKey} already has a ${valueName} value, which the tests do not replace.`);

        this.given = true;
        await writePolicy(allArguments(added));
        return {};
    }

    async takeBack() {
        if (!this.given) return;

        // `give` found no value for Bravo.exe, so a value that now holds the tests' data is the one that `give`
        // wrote
        await deleteWrittenPolicy();

        this.given = false;
    }
}

/**
 * Chooses how the WebView2 control gets the argument: the environment variable in a process that is not
 * elevated, the machine policy in an elevated process on a GitHub Actions runner. Throws in an elevated
 * process anywhere else.
 */
export async function chooseWebViewSettings(): Promise<WebViewSettings> {
    if (!await isElevated())
        return new EnvironmentVariables();

    if (!onGitHubActions())
        throw new Error('The tests are running in an elevated process, whose webview ignores the WebView2 runtime environment variables. Run them from a terminal that is not elevated.');

    return new MachinePolicies();
}

/**
 * Runs once at the end of a test run (global-teardown.ts). On a GitHub Actions runner, it deletes the policy
 * value if a test left it behind. deleteWrittenPolicy recognizes the tests' value by its data.
 */
export async function removeLeftPolicies() {
    if (!onGitHubActions() || !await isElevated()) return;

    await deleteWrittenPolicy();
}

function onGitHubActions() {
    return process.env.GITHUB_ACTIONS === 'true';
}

/** Returns true if `whoami /groups` lists the High integrity level, S-1-16-12288, which means the process is elevated. */
async function isElevated(): Promise<boolean> {
    const { stdout } = await whoami(['/groups', '/fo', 'csv', '/nh']);
    return stdout.includes('"S-1-16-12288"');
}

/** Returns the data of the Bravo.exe value under the policy key, or undefined if the value does not exist. */
async function readPolicy(): Promise<string | undefined> {
    let stdout: string;
    try {
        ({ stdout } = await reg(['query', argumentsKey, '/v', valueName]));
    } catch {
        // reg.exe exits with code 1 when the key or the value does not exist
        return undefined;
    }

    return /^\s+Bravo\.exe\s+REG_\w+\s+(.*?)\s*$/im.exec(stdout)?.[1] ?? '';
}

function allArguments(added: string[] = []) {
    return [browserArguments, ...added].join(' ');
}

async function writePolicy(data: string) {
    await reg(['add', argumentsKey, '/v', valueName, '/t', 'REG_SZ', '/d', data, '/f']);
}

/**
 * Deletes the Bravo.exe value only if its data is the argument that the tests write, either alone or followed by
 * the arguments that a test added.
 */
async function deleteWrittenPolicy() {
    const data = await readPolicy();
    if (data === browserArguments || data?.startsWith(`${browserArguments} `))
        await reg(['delete', argumentsKey, '/v', valueName, '/f']);
}

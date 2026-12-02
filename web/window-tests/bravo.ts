import { type ChildProcess, execFile, spawn } from 'node:child_process';
import { existsSync, realpathSync } from 'node:fs';
import { mkdtemp, readdir, readFile, rm, writeFile } from 'node:fs/promises';
import os from 'node:os';
import path from 'node:path';
import { setTimeout as delay } from 'node:timers/promises';
import { promisify } from 'node:util';
import { type Browser, chromium, expect, type Page, type Request, test as base } from '@playwright/test';
import { PolicyKey, type PolicyValues } from './policy-key';
import { TestIngestion } from './test-ingestion';
import { type TestProxyKind, TestProxyServer } from './test-proxy';
import { releasedFeed, UpdateFeedServer } from './update-feed';
import { chooseWebViewSettings, type WebViewSettings } from './webview-settings';

// The test fixture of the window tests. For each test it starts the Bravo.exe that the build wrote, attaches
// Playwright to the web UI in its WebView2 control with connectOverCDP, and closes the application as a user
// does, by closing the main window.
//
// A test runs the application as the build wrote it. What differs from a normal start comes from the options of
// a development build on the command line, and from outside the process:
// - The WebView2 runtime itself reads the browser argument that opens the Chrome DevTools Protocol port
//   (webview-settings.ts).
// - --dev-data-folder names a new temporary data folder, which holds the settings file and the WebView2 user
//   data folder: no test reads or writes the data of the developer.
// - --dev-update-feed, --dev-policy-key and --dev-telemetry-endpoint name the update feed (update-feed.ts),
//   the policy registry key (policy-key.ts) and the telemetry endpoint (test-ingestion.ts) of the test.
//
// The fixture options (updateFeed, settingsFile, policies, proxyServer, telemetry) are described where
// `test` defines them.

const executable = path.join(__dirname, '..', '..', 'artifacts', 'bin', 'Bravo.Desktop', 'release', 'Bravo.exe');
const bundle = path.join(path.dirname(executable), 'wwwroot', 'js', 'main.js');
const pageOrigin = 'https://bravo.invalid';
const settingsFileName = 'usersettings.json';
const reportsPath = '/power-bi/desktop/reports';

/** The text of the error page of a feature whose calls have no route in the host API yet. */
export const featureNotAvailable = 'This feature is not available yet.';

/** The viewport size that the fixture gives the page in every test, whatever the size of the main window. */
export const pageSize = { width: 1280, height: 800 };

const startSeconds = 60;
const closeSeconds = 10;

const execFileAsync = promisify(execFile);

/** A request that the web UI sent. Its headers are not recorded: the Authorization header holds the API token. */
export interface PageRequest {
    method: string
    url: string
}

export interface ConsoleEntry {
    type: string
    text: string
}

/** The response with which a test fulfills a request of the web UI in place of the host. */
interface HostAnswer {
    status: number
    json?: unknown
    contentType?: string
}

/**
 * The application that the fixture started for one test, with the requests, the console messages and the
 * uncaught errors of its web UI since Playwright attached to the page.
 */
export class Bravo {

    readonly requests: PageRequest[] = [];
    readonly console: ConsoleEntry[] = [];
    readonly pageErrors: string[] = [];
    /** The URLs of the POST /browser/open requests that answerBrowserRequests fulfilled. */
    readonly openedInBrowser: string[] = [];
    private readonly answers = new Map<string, (request: Request) => HostAnswer>();

    /**
     * @param address The base URL of the host API, read from window.bravoHost.
     * @param proxy The test proxy server, when the test sets the proxyServer option.
     * @param ingestion The test telemetry endpoint, when the test sets the telemetry option.
     */
    constructor(readonly page: Page, readonly address: string, readonly dataFolder: string, readonly proxy?: TestProxyServer, readonly ingestion?: TestIngestion) {
        page.on('request', request => this.requests.push({ method: request.method(), url: request.url() }));
        page.on('console', message => this.console.push({ type: message.type(), text: message.text() }));
        page.on('pageerror', error => this.pageErrors.push(String(error)));
    }

    /** The requests of the web UI to the host API, as `METHOD /path`: no query string and no CORS preflight request. */
    hostRequests(): string[] {
        return this.requests
            .filter(request => request.url.startsWith(`${this.address}/`) && request.method !== 'OPTIONS')
            .map(request => `${request.method} ${new URL(request.url).pathname}`);
    }

    async readSettingsFile(): Promise<string> {
        return await readFile(path.join(this.dataFolder, settingsFileName), 'utf8');
    }

    clear() {
        this.requests.length = 0;
        this.console.length = 0;
        this.pageErrors.length = 0;
        this.openedInBrowser.length = 0;
    }

    /**
     * Fulfills POST /browser/open in place of the host and records the requested URL in `openedInBrowser`. A
     * test that clicks a link calls it first: the host would open the default browser of the machine.
     */
    async answerBrowserRequests() {
        await this.answerInPlaceOfHost('/browser/open', request => {
            this.openedInBrowser.push((<{ address: string }>request.postDataJSON()).address);
            return { status: 204 };
        });
    }

    /**
     * Fulfills the two proxy credential requests in place of the host. POST /network/proxy-credentials/prompt
     * returns `entered`: true for a user who entered credentials, false for a user who canceled. DELETE
     * /network/proxy-credentials returns status 204. A test that sends either request calls it first: the
     * host would show the Windows credential dialog, which a test cannot close, and would delete the stored
     * credential from the Windows Credential Manager of the machine.
     */
    async answerProxyCredentialRequests(entered: boolean) {
        await this.answerInPlaceOfHost('/network/proxy-credentials', request =>
            (request.method() === 'DELETE' ? { status: 204 } : { status: 200, json: { entered } }));
    }

    /**
     * Fulfills GET /power-bi/desktop/reports in place of the host with `reports`, the reports that Power BI
     * Desktop has open. A test that needs a known list calls it first: the host would list what the computer of
     * the test has open, nothing on a GitHub Actions runner and any report on the computer of a developer.
     */
    async answerReportRequests(reports: unknown[]) {
        await this.answerInPlaceOfHost(reportsPath, () => ({ status: 200, json: reports }));
    }

    /**
     * Fulfills GET /power-bi/desktop/reports in place of the host with the response to an expected error of a use
     * case: status 409 and a problem details object with `code`. A later call of answerReportRequests replaces
     * it.
     */
    async answerReportRequestsWithProblem(code: string) {
        const problem = { status: 409, code, detail: 'The answer of a window test.' };
        await this.answerInPlaceOfHost(reportsPath, () => ({ status: 409, json: problem, contentType: 'application/problem+json' }));
    }

    /** The requests of the web UI for the reports of Power BI Desktop, whether the host or the test fulfilled them. */
    reportRequests(): string[] {
        return this.hostRequests().filter(request => request === `GET ${reportsPath}`);
    }

    /**
     * Fulfills the requests to the host API whose path starts with `prefix`. A second call for the same prefix
     * replaces the answer. Only a test that needs it adds a route. While a page has a route, Playwright
     * disables the HTTP cache (https://playwright.dev/docs/api/class-page#page-route) and fulfills every CORS
     * preflight request of the page itself, so the host receives none. The tests without a route still
     * exercise the CORS policy of the host.
     */
    private async answerInPlaceOfHost(prefix: string, answer: (request: Request) => HostAnswer) {
        const isRouted = this.answers.has(prefix);
        this.answers.set(prefix, answer);
        if (isRouted) return;

        await this.page.route(url => url.href.startsWith(`${this.address}${prefix}`), async route => {
            const { status, json, contentType } = this.answers.get(prefix)(route.request());
            await route.fulfill({ status, json, contentType, headers: { 'Access-Control-Allow-Origin': pageOrigin } });
        });
    }

    /** Starts a second Bravo.exe process while the application runs, as a user or Power BI Desktop does, and returns its exit code. */
    async startAgain(args: string[]): Promise<number> {
        const second = new BravoProcess(args, {});
        const code = await second.exitWithin(startSeconds);
        if (code === undefined) {
            await second.kill();
            throw new Error(`The second start of Bravo.exe did not end within ${startSeconds} seconds: its processes were ended.`);
        }

        return code;
    }
}

/** A Bravo.exe process. It is spawned without a shell, so that child.pid is the process ID of Bravo.exe itself. */
class BravoProcess {

    readonly child: ChildProcess;
    readonly exited: Promise<number>;
    exitCode: number | undefined;

    constructor(args: string[], environment: NodeJS.ProcessEnv) {

        // The application does not inherit the WEBVIEW2_* variables or the proxy variables (HTTP_PROXY,
        // HTTPS_PROXY, ALL_PROXY, NO_PROXY) of the process that runs the tests. A WEBVIEW2_* variable overrides
        // a setting of the WebView2 runtime, and .NET takes its default proxy from the proxy variables in
        // preference to the Windows proxy settings.
        const inherited = Object.fromEntries(Object.entries(process.env)
            .filter(([name]) => !name.startsWith('WEBVIEW2_') && !/^(HTTP|HTTPS|ALL|NO)_PROXY$/i.test(name)));

        this.child = spawn(executable, args, { env: { ...inherited, ...environment }, stdio: 'ignore' });
        this.exited = new Promise((resolve, reject) => {
            this.child.once('error', reject);
            this.child.once('exit', code => {
                this.exitCode = code ?? -1;
                resolve(this.exitCode);
            });
        });

        // A spawn error rejects `exited`, and the code that awaits `exited` reports it. This empty handler only
        // prevents an unhandled promise rejection while nothing awaits `exited` yet.
        this.exited.catch(() => { });
    }

    get running() {
        return this.exitCode === undefined;
    }

    /** Returns the exit code, or undefined if the process is still running after `seconds`. */
    async exitWithin(seconds: number): Promise<number | undefined> {
        const timer = new AbortController();
        try {
            return await Promise.race([this.exited, delay(seconds * 1000, undefined, { signal: timer.signal })]);
        } finally {
            timer.abort();
        }
    }

    /**
     * Asks the main window to close, as a user does, and returns the exit code. If the process is still running
     * after closeSeconds, kills its process tree and throws.
     */
    async close(): Promise<number> {
        if (!this.running) return this.exitCode;

        // Without /F, taskkill does not terminate the process: it posts WM_CLOSE to its windows
        await execFileAsync('taskkill', ['/PID', String(this.child.pid)]).catch(() => { });

        const code = await this.exitWithin(closeSeconds);
        if (code === undefined) {
            await this.kill();
            throw new Error(`Bravo.exe did not close within ${closeSeconds} seconds of the request to close its window: its processes were ended.`);
        }

        return code;
    }

    async kill() {
        if (this.running)
            await execFileAsync('taskkill', ['/PID', String(this.child.pid), '/T', '/F']).catch(() => { });
    }
}

function checkBuild() {
    const build = 'In web/, run "npm run build:UI"; then, at the root of the repository, "dotnet build src/Bravo.Desktop -c Release"';
    if (!existsSync(executable))
        throw new Error(`Bravo.exe is not there: ${executable}. ${build}.`);
    if (!existsSync(bundle))
        throw new Error(`The bundle of the user interface is not beside Bravo.exe: ${bundle}. ${build}, which copies it there.`);
}

/**
 * Polls `probe` every 100 ms until it returns a value. Throws if the application exits first, or if startSeconds
 * pass: `explain` then adds its text to the error message.
 */
async function waitFor<T>(what: string, application: BravoProcess, probe: () => Promise<T | undefined>, explain = async () => ''): Promise<T> {
    const limit = Date.now() + startSeconds * 1000;
    for (; ;) {
        const value = await probe();
        if (value !== undefined) return value;

        if (!application.running) {
            // Exit code 0 before the page exists: a development build was already running, and the single
            // instance handed this start over to it
            if (application.exitCode === 0)
                throw new Error('A development build of Bravo is already running, and the start of the test was handed over to it: close its window and run the tests again.');
            throw new Error(`Bravo.exe ended with code ${application.exitCode} before ${what} was there.`);
        }
        if (Date.now() > limit)
            throw new Error(`Bravo.exe did not show ${what} within ${startSeconds} seconds. ${await explain()}`.trimEnd());

        await delay(100);
    }
}

/**
 * Describes a start that timed out, for the error message: the title of the main window, the command lines of
 * the WebView2 browser processes of every Bravo.exe on the machine, and the names of the files in the data
 * folder of the test and in the EBWebView folder inside it.
 */
async function describeStart(application: BravoProcess, dataFolder: string): Promise<string> {
    const names = async (folder: string) => (await readdir(folder).catch((): string[] => [])).sort().join(', ') || 'nothing';
    const script = `
        $title = (Get-Process -Id $env:BRAVO_TEST_PID).MainWindowTitle
        $browsers = Get-CimInstance Win32_Process -Filter "Name = 'msedgewebview2.exe'" |
            Where-Object { $_.CommandLine -match 'webview-exe-name=Bravo.exe' -and $_.CommandLine -notmatch ' --type=' } |
            ForEach-Object { $_.CommandLine }
        "The main window of Bravo.exe is titled '$title'. The browser processes of the webviews of Bravo.exe run as: $($browsers -join ' | ')."`;
    const { stdout } = await execFileAsync('powershell.exe', ['-NoProfile', '-NonInteractive', '-Command', script],
        { env: { ...process.env, BRAVO_TEST_PID: String(application.child.pid) } }).catch(error => ({ stdout: String(error) }));
    return `${stdout.trim().replace(/\r?\n/g, ' ')} The data folder holds ${await names(dataFolder)}; the folder EBWebView of its profile holds ${await names(engineFolder(dataFolder))}.`;
}

/**
 * The EBWebView folder, where the WebView2 runtime keeps its browser data. It is in the WebView2 user data
 * folder, which the application creates as `WebView2` in its data folder.
 */
function engineFolder(dataFolder: string) {
    return path.join(dataFolder, 'WebView2', 'EBWebView');
}

/**
 * Reads the Chrome DevTools Protocol port from the DevToolsActivePort file, which the WebView2 browser process
 * writes in the EBWebView folder once it listens. Returns undefined while the file does not exist.
 */
async function readDevToolsPort(dataFolder: string): Promise<number | undefined> {
    try {
        const [port] = (await readFile(path.join(engineFolder(dataFolder), 'DevToolsActivePort'), 'utf8')).split('\n');
        return Number(port) || undefined;
    } catch {
        return undefined;
    }
}

/**
 * Returns true once the DevTools HTTP endpoint lists a page target at the origin of the web UI (GET /json/list).
 * The fixture attaches Playwright only after that.
 */
async function hasPage(port: number): Promise<true | undefined> {
    const targets = <{ type: string, url: string }[]>await (await fetch(`http://127.0.0.1:${port}/json/list`)).json();
    return targets.some(target => target.type === 'page' && target.url.startsWith(pageOrigin)) || undefined;
}

/**
 * Returns the IDs of the msedgewebview2.exe processes whose command line contains the name of the data folder:
 * the WebView2 processes of one test. They exit a short time after Bravo.exe.
 */
async function webViewProcesses(dataFolder: string): Promise<number[]> {
    const { stdout } = await execFileAsync('powershell.exe', ['-NoProfile', '-NonInteractive', '-Command',
        "Get-CimInstance Win32_Process -Filter \"Name = 'msedgewebview2.exe'\" | Where-Object { $_.CommandLine -and $_.CommandLine.Contains($env:BRAVO_TEST_FOLDER) } | ForEach-Object { $_.ProcessId }"],
        { env: { ...process.env, BRAVO_TEST_FOLDER: path.basename(dataFolder) } });
    return stdout.split(/\s+/).filter(id => id).map(Number);
}

async function waitForWebViewEnd(dataFolder: string) {
    const limit = Date.now() + closeSeconds * 1000;
    let left = await webViewProcesses(dataFolder);
    while (left.length && Date.now() < limit) {
        await delay(250);
        left = await webViewProcesses(dataFolder);
    }
    if (left.length) {
        await Promise.all(left.map(id => execFileAsync('taskkill', ['/PID', String(id), '/F']).catch(() => { })));
        throw new Error(`${left.length} processes of the webview still ran ${closeSeconds} seconds after Bravo.exe ended: they were ended.`);
    }
}

/**
 * Closes the application, waits until its WebView2 processes have exited and deletes the data folder. Returns
 * the exit code of Bravo.exe.
 */
async function end(application: BravoProcess | undefined, browser: Browser | undefined, dataFolder: string): Promise<number | undefined> {
    try {
        return await application?.close();
    } finally {
        // Playwright disconnects only after Bravo.exe has exited
        await browser?.close().catch(() => { });
        try {
            await waitForWebViewEnd(dataFolder);
        } finally {
            await rm(dataFolder, { recursive: true, force: true, maxRetries: 10 });
        }
    }
}

/**
 * Returns the text of a settings file whose proxy is the custom proxy server at `address`. The settings file
 * stores an enum as a number: 2 is the Custom proxy type.
 */
function proxySettings(address: string) {
    return JSON.stringify({ proxy: { type: 2, useDefaultCredentials: true, address, bypassOnLocal: false } });
}

interface PageWithHost {
    bravoHost: { address: string }
}

export const test = base.extend<{ bravo: Bravo, updateFeed: string | null, settingsFile: string | null, policies: PolicyValues | null, proxyServer: TestProxyKind | null, telemetry: boolean }, { webView: WebViewSettings }>({

    // The text of the update feed that the application reads, from a server of the test. The default is the
    // feed of release 1.0.14, which is older than any build. With null the application has no update feed, and
    // its update check fails.
    updateFeed: [releasedFeed, { option: true }],

    // The text of the settings file that the fixture writes to the data folder before it starts the
    // application. With null, the default, the data folder has no settings file.
    settingsFile: [null, { option: true }],

    // The policy values that the application reads at startup, by policy name. With null, the default, the
    // application reads no policy key.
    policies: [null, { option: true }],

    // The behavior of the test proxy server: "answers" returns the update feed to every request, "asks"
    // responds with status 407. The fixture writes a settings file that sets the server as the custom proxy,
    // so a test sets this option or settingsFile, not both. With null, the default, the test has no proxy
    // server.
    proxyServer: [null, { option: true }],

    // Whether the application sends telemetry, to an ingestion endpoint of the test. By default it sends none.
    telemetry: [false, { option: true }],

    // How the WebView2 control gets the remote debugging argument. It is chosen once for each worker and
    // written to the output of the run.
    webView: [async ({ }, use) => {
        const webView = await chooseWebViewSettings();
        console.log(`The webview of Bravo.exe gets the DevTools port from ${webView.source}.`);
        await use(webView);
    }, { scope: 'worker' }],

    // The fixture has a timeout of its own for starting and closing the application, separate from the test
    // timeout
    bravo: [async ({ webView, updateFeed, settingsFile, policies, proxyServer, telemetry }, use, testInfo) => {
        checkBuild();

        // os.tmpdir() can return a short 8.3 path, as it does on a GitHub Actions runner. realpathSync.native
        // converts it to the long path.
        const dataFolder = await mkdtemp(path.join(realpathSync.native(os.tmpdir()), 'bravo-window-test-'));

        let feed: UpdateFeedServer | undefined;
        let testProxy: TestProxyServer | undefined;
        let ingestion: TestIngestion | undefined;
        let policyKey: PolicyKey | undefined;
        let application: BravoProcess | undefined;
        let browser: Browser | undefined;
        let failure: unknown;
        try {
            if (proxyServer !== null && settingsFile !== null)
                throw new Error('A test gives the option proxyServer or the file of the settings, not both.');

            testProxy = (proxyServer === null ? undefined : await TestProxyServer.start(proxyServer, updateFeed ?? releasedFeed));
            const settings = (testProxy ? proxySettings(testProxy.address) : settingsFile);
            if (settings !== null)
                await writeFile(path.join(dataFolder, settingsFileName), settings, 'utf8');

            feed = (updateFeed === null ? undefined : await UpdateFeedServer.start(updateFeed));
            policyKey = (policies === null ? undefined : await PolicyKey.write(policies));
            ingestion = (telemetry ? await TestIngestion.start(pageOrigin) : undefined);
            const args = [
                `--dev-data-folder=${dataFolder}`,
                ...(feed ? [`--dev-update-feed=${feed.address}`] : []),
                ...(policyKey ? [`--dev-policy-key=${policyKey.name}`] : []),
                ...(ingestion ? [`--dev-telemetry-endpoint=${ingestion.origin}`] : [])
            ];
            const started = new BravoProcess(args, await webView.give());
            application = started;

            const port = await waitFor('the DevTools protocol', started, () => readDevToolsPort(dataFolder), () => describeStart(started, dataFolder));
            await waitFor('its page', started, () => hasPage(port));

            // connectOverCDP has lower fidelity than a connection over the Playwright protocol, so a Playwright
            // feature may not work on this page:
            // https://playwright.dev/docs/api/class-browsertype#browser-type-connect-over-cdp
            browser = await chromium.connectOverCDP(`http://127.0.0.1:${port}`);
            const context = browser.contexts()[0];

            // /json/list reports the URL that the first navigation is loading, and page.url() the URL of the
            // last committed navigation. On a slow first start the two differ for a while, so wait until
            // Playwright reports the page at the origin of the web UI.
            const page = await waitFor('its page to Playwright', started,
                async () => context.pages().find(candidate => candidate.url().startsWith(pageOrigin)),
                async () => `Playwright tells the pages ${context.pages().map(candidate => candidate.url()).join(', ') || 'none'}.`);

            // The fixture records the trace itself (the trace option of playwright.config.ts is off) and keeps
            // it only when the test fails. A trace contains the request headers, and therefore the API token.
            // The token is valid only for this Bravo.exe process, which exits at the end of the test.
            await context.tracing.start({ title: testInfo.title, screenshots: true, snapshots: true });

            await page.setViewportSize(pageSize);

            // Playwright emulates the light color scheme by default. Without the emulation, the page has the
            // prefers-color-scheme that the host sets on the WebView2 profile from the theme of the user.
            await page.emulateMedia({ colorScheme: null });

            // Read the base URL only: no test reads the API token
            const address = await page.evaluate(() => (<PageWithHost><unknown>window).bravoHost.address);
            const bravo = new Bravo(page, address, dataFolder, testProxy, ingestion);

            await expect(page.locator('#ctrl-theme'), 'The page did not start').toBeVisible({ timeout: startSeconds * 1000 });

            await use(bravo);

            if (testInfo.status !== testInfo.expectedStatus) {
                const screenshot = testInfo.outputPath('screenshot.png');
                await page.screenshot({ path: screenshot });
                const trace = testInfo.outputPath('trace.zip');
                await context.tracing.stop({ path: trace });
                testInfo.attachments.push(
                    { name: 'screenshot', path: screenshot, contentType: 'image/png' },
                    { name: 'trace', path: trace, contentType: 'application/zip' });
            } else {
                await context.tracing.stop();
            }

        } catch (error) {
            failure = error;
        }

        let code: number | undefined;
        try {
            code = await end(application, browser, dataFolder);
        } finally {
            await feed?.close();
            await testProxy?.close();
            await ingestion?.close();
            await policyKey?.remove();
            await webView.takeBack();
        }

        if (failure instanceof Error && code !== undefined) {
            // The exit code of Bravo.exe tells how the application ended: add it to the error of the test
            failure.message += `\nBravo.exe ended with code ${code}.`;
        }
        if (failure)
            throw failure;

        expect(code, 'The exit code of Bravo.exe, closed as a user closes it').toBe(0);
    }, { timeout: (2 * startSeconds + 3 * closeSeconds) * 1000 }]
});

export { expect };

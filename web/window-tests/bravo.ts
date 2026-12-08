import { type ChildProcess, spawn } from 'node:child_process';
import { existsSync, realpathSync } from 'node:fs';
import { mkdtemp, readdir, readFile, rm, writeFile } from 'node:fs/promises';
import os from 'node:os';
import path from 'node:path';
import { setTimeout as delay } from 'node:timers/promises';
import { type Browser, type BrowserContext, chromium, expect, type Page, type Request, test as base, type TestInfo } from '@playwright/test';
import { PolicyKey, type PolicyValues } from './policy-key';
import { TestIngestion } from './test-ingestion';
import { type TestProxyKind, TestProxyServer } from './test-proxy';
import { releasedFeed, UpdateFeedServer } from './update-feed';
import { chooseWebViewSettings, type WebViewSettings } from './webview-settings';
import { powershell, taskkill } from './windows-tools';

// The fixture for the window tests. For each test, it starts the Bravo.exe that the build produced, attaches
// Playwright to the web UI in its WebView2 control with connectOverCDP, and closes the application the way a user
// does, by closing the main window.
//
// A test runs the application as the build produced it. What differs from a normal startup comes from the
// command-line options of a development build and from outside the process:
// - The WebView2 runtime itself reads the browser argument that opens the Chrome DevTools Protocol port
//   (webview-settings.ts).
// - --dev-data-folder specifies a new temporary data folder, which holds the settings file and the WebView2 user
//   data folder, so no test reads or writes the developer's data.
// - --dev-update-feed, --dev-policy-key and --dev-telemetry-endpoint specify the test's update feed
//   (update-feed.ts), policy registry key (policy-key.ts) and telemetry endpoint (test-ingestion.ts).
//
// The fixture options (updateFeed, settingsFile, policies, proxyServer, telemetry) are described where `test`
// defines them.

const executable = path.join(__dirname, '..', '..', 'artifacts', 'bin', 'Bravo.Desktop', 'release', 'Bravo.exe');
const bundle = path.join(path.dirname(executable), 'wwwroot', 'js', 'main.js');
const pageOrigin = 'https://bravo.invalid';
const settingsFileName = 'usersettings.json';
const reportsPath = '/power-bi/desktop/reports';
const openReportPath = '/power-bi/desktop/reports/open';
const environmentsPath = '/power-bi/service/environments/discover';
const signInPath = '/power-bi/service/account/sign-in';
const signInSilentlyPath = '/power-bi/service/account/sign-in-silently';
const signOutPath = '/power-bi/service/account/sign-out';
const accountPicturePath = '/power-bi/service/account/picture';
const semanticModelsPath = '/power-bi/service/semantic-models';

/** The name prefix of the data folder that the fixture creates for each test in the temporary folder. */
const dataFolderPrefix = 'bravo-window-test-';

/** The error page text for a feature whose calls don't have a route in the host API yet. */
export const featureNotAvailable = 'This feature is not available yet.';

/** The viewport size that the fixture sets on the page in every test, regardless of the main window size. */
export const pageSize = { width: 1280, height: 800 };

const startSeconds = 60;
const closeSeconds = 10;

/** A request that the web UI sent. Headers aren't recorded because the Authorization header holds the API token. */
export interface PageRequest {
    method: string
    url: string
}

export interface ConsoleEntry {
    type: string
    text: string
}

/** The response that a test uses to fulfill a web UI request instead of the host. */
interface HostAnswer {
    status: number
    json?: unknown
    contentType?: string
}

/** Answers a web UI request instead of the host, with a response or a promise of one. */
type HostAnswerer = (request: Request) => HostAnswer | Promise<HostAnswer>;

/**
 * Represents the application that the fixture started for one test, with the requests, console messages and
 * uncaught errors of its web UI since Playwright attached to the page.
 */
export class Bravo {

    readonly requests: PageRequest[] = [];
    readonly console: ConsoleEntry[] = [];
    readonly pageErrors: string[] = [];
    /** The URLs of the POST /browser/open requests that answerBrowserRequests fulfilled. */
    readonly openedInBrowser: string[] = [];
    /** The paths of the POST /power-bi/desktop/reports/open requests that the test handled instead of the host. */
    readonly openedFiles: string[] = [];
    /** The bodies of the interactive and silent sign-in requests that the test intercepted. */
    readonly signInRequests: { email: string, environmentName: string }[] = [];
    private readonly answers = new Map<string, HostAnswerer>();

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

    /** The web UI's requests to the host API, as `METHOD /path`, without query strings or CORS preflight requests. */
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
        this.openedFiles.length = 0;
        this.signInRequests.length = 0;
    }

    /**
     * Fulfills POST /browser/open instead of the host and records the requested URL in `openedInBrowser`. A test
     * that clicks a link calls this method first, because otherwise the host would open the machine's default
     * browser.
     */
    async answerBrowserRequests() {
        await this.answerInPlaceOfHost('/browser/open', request => {
            this.openedInBrowser.push((<{ address: string }>request.postDataJSON()).address);
            return { status: 204 };
        });
    }

    /**
     * Fulfills the two proxy credential requests instead of the host. POST /network/proxy-credentials/prompt
     * returns `entered`: true for a user who entered credentials, false for a user who canceled. DELETE
     * /network/proxy-credentials returns status 204. A test that sends either request calls this method first,
     * because otherwise the host would show the Windows credential dialog, which a test can't close, and would
     * delete the stored credential from the machine's Windows Credential Manager.
     */
    async answerProxyCredentialRequests(entered: boolean) {
        await this.answerInPlaceOfHost('/network/proxy-credentials/prompt', () => ({ status: 200, json: { entered } }));
        await this.answerInPlaceOfHost('/network/proxy-credentials', () => ({ status: 204 }));
    }

    /**
     * Fulfills GET /power-bi/desktop/reports instead of the host with `reports`, the reports that Power BI
     * Desktop has open. A test that needs a known list calls this method first, because otherwise the host
     * would list whatever is open on the test machine: nothing on a GitHub Actions runner, and any report on a
     * developer's machine.
     */
    async answerReportRequests(reports: unknown[]) {
        await this.answerInPlaceOfHost(reportsPath, () => ({ status: 200, json: reports }));
    }

    /**
     * Fulfills GET /power-bi/desktop/reports instead of the host with the response to an error that a use case
     * anticipated: status 409 and a problem details object with a `code` member. A later call to
     * answerReportRequests replaces it.
     */
    async answerReportRequestsWithProblem(code: string) {
        await this.answerInPlaceOfHost(reportsPath, () => problemAnswer(code));
    }

    /**
     * Fulfills POST /files/choose instead of the host with `path`, the file that the user chose, or with no path
     * when `path` is null, as when the user cancels. A test that clicks Browse in the Connect dialog calls this
     * method first, because otherwise the host would show the Windows Open dialog, which a test can't close.
     */
    async answerFileRequests(path: string | null) {
        await this.answerInPlaceOfHost('/files/choose', () => ({ status: 200, json: (path === null ? {} : { path }) }));
    }

    /**
     * Fulfills POST /power-bi/desktop/reports/open instead of the host with `report`, the report for the file once
     * Power BI Desktop has loaded it, or with no report when `report` is null, as when the user closes Power BI
     * Desktop while it's loading the file. A test that opens a file calls this method or one of the next two
     * first, because otherwise the host would start Power BI Desktop on the test machine. All three methods
     * record the requested path in `openedFiles`.
     */
    async answerOpenReportRequests(report: object | null) {
        await this.answerOpenReportRequestsWith({ status: 200, json: (report === null ? {} : { report }) });
    }

    /** Fulfills POST /power-bi/desktop/reports/open instead of the host with the response for the error `code`. */
    async answerOpenReportRequestsWithProblem(code: string) {
        await this.answerOpenReportRequestsWith(problemAnswer(code));
    }

    /**
     * Intercepts POST /power-bi/desktop/reports/open instead of the host and never responds, as if Power BI
     * Desktop were still loading the file.
     */
    async leaveOpenReportRequestsPending() {
        await this.answerOpenReportRequestsWith(new Promise<HostAnswer>(() => {}));
    }

    private async answerOpenReportRequestsWith(answer: HostAnswer | Promise<HostAnswer>) {
        await this.answerInPlaceOfHost(openReportPath, request => {
            this.openedFiles.push((<{ path: string }>request.postDataJSON()).path);
            return answer;
        });
    }

    /**
     * Mocks the host's sign-in routes for an account in a single environment, GlobalCloud. Environment discovery
     * returns that environment. Both sign-in routes return `account`, or no account if `account` is null, as
     * when the user closes the sign-in window. Sign-out succeeds, and the account has no picture.
     *
     * A test that signs in must call this method or mockSignInFailure first. Otherwise the host would call the
     * Power BI service and Microsoft Entra ID and show the Windows sign-in window. Both methods record the body
     * of each sign-in request in `signInRequests`.
     */
    async mockSignIn(account: object | null) {
        await this.mockSignInWith({ status: 200, json: (account === null ? {} : { account }) });
    }

    /** Like mockSignIn, but both sign-in routes fail with status 409 and the problem code `code`. */
    async mockSignInFailure(code: string) {
        await this.mockSignInWith(problemAnswer(code));
    }

    private async mockSignInWith(answer: HostAnswer) {
        const recordAndAnswer: HostAnswerer = request => {
            this.signInRequests.push(<{ email: string, environmentName: string }>request.postDataJSON());
            return answer;
        };

        await this.answerInPlaceOfHost(environmentsPath, () => ({ status: 200, json: [{ name: 'GlobalCloud', description: 'Power BI' }] }));
        await this.answerInPlaceOfHost(signInPath, recordAndAnswer);
        await this.answerInPlaceOfHost(signInSilentlyPath, recordAndAnswer);
        await this.answerInPlaceOfHost(signOutPath, () => ({ status: 204 }));
        await this.answerInPlaceOfHost(accountPicturePath, () => ({ status: 200, json: {} }));
    }

    /**
     * Mocks GET /power-bi/service/semantic-models to return `models`. Without a mock, the test host has no
     * signed-in account and responds with SignInRequired.
     */
    async mockSemanticModels(models: unknown[]) {
        await this.answerInPlaceOfHost(semanticModelsPath, () => ({ status: 200, json: models }));
    }

    /** Mocks GET /power-bi/service/semantic-models to fail with status 409 and the problem code `code`. */
    async mockSemanticModelsFailure(code: string) {
        await this.answerInPlaceOfHost(semanticModelsPath, () => problemAnswer(code));
    }

    /** The web UI's requests for the Power BI Desktop reports, whether the host or the test fulfilled them. */
    reportRequests(): string[] {
        return this.hostRequests().filter(request => request === `GET ${reportsPath}`);
    }

    /**
     * Fulfills the requests to the host API at `apiPath`, whatever their query string, but not those at a longer
     * path that starts with it, such as /power-bi/desktop/reports/open for /power-bi/desktop/reports. A second call
     * for the same path replaces the answer. Only a test that needs a route adds one. While a page has a route,
     * Playwright disables the HTTP cache (https://playwright.dev/docs/api/class-page#page-route) and fulfills every
     * CORS preflight request from the page itself, so the host receives none. The tests without a route still
     * exercise the host's CORS policy.
     */
    private async answerInPlaceOfHost(apiPath: string, answer: HostAnswerer) {
        const isRouted = this.answers.has(apiPath);
        this.answers.set(apiPath, answer);
        if (isRouted) return;

        await this.page.route(url => `${url.origin}${url.pathname}` === `${this.address}${apiPath}`, async route => {
            const { status, json, contentType } = await this.answers.get(apiPath)(route.request());
            await route.fulfill({ status, json, contentType, headers: { 'Access-Control-Allow-Origin': pageOrigin } });
        });
    }

    /**
     * Starts a second Bravo.exe process while the application runs, as a user or Power BI Desktop does, and returns
     * its exit code. The second process gets the same data folder, because the single instance key includes it.
     */
    async startAgain(args: string[]): Promise<number> {
        const second = new BravoProcess([`--dev-data-folder=${this.dataFolder}`, ...args], {});
        const code = await second.exitWithin(startSeconds);
        if (code === undefined) {
            await second.kill();
            throw new Error(`The second Bravo.exe process did not exit within ${startSeconds} seconds, so its processes were terminated.`);
        }

        return code;
    }
}

/**
 * The host's response to an error that a use case anticipated: status 409 and a problem details object with a
 * `code` member.
 */
function problemAnswer(code: string): HostAnswer {
    const problem = { status: 409, code, detail: 'The answer of a window test.' };
    return { status: 409, json: problem, contentType: 'application/problem+json' };
}

/** A Bravo.exe process. It is spawned without a shell, so that child.pid is the process ID of Bravo.exe itself. */
class BravoProcess {

    readonly child: ChildProcess;
    readonly exited: Promise<number>;
    exitCode: number | undefined;

    constructor(args: string[], environment: NodeJS.ProcessEnv) {

        // The application doesn't inherit the WEBVIEW2_* variables or the proxy variables (HTTP_PROXY, HTTPS_PROXY,
        // ALL_PROXY, NO_PROXY) of the process that runs the tests. A WEBVIEW2_* variable overrides a WebView2
        // runtime setting, and .NET takes its default proxy from the proxy variables in preference to the Windows
        // proxy settings.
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

        // Without /F, taskkill doesn't terminate the process but posts WM_CLOSE to its windows
        await taskkill(['/PID', String(this.child.pid)]).catch(() => { });

        const code = await this.exitWithin(closeSeconds);
        if (code === undefined) {
            await this.kill();
            throw new Error(`Bravo.exe did not close within ${closeSeconds} seconds after the request to close its window, so its processes were terminated.`);
        }

        return code;
    }

    async kill() {
        if (this.running)
            await taskkill(['/PID', String(this.child.pid), '/T', '/F']).catch(() => { });
    }
}

function checkBuild() {
    const build = 'In web/, run "npm run build:UI". Then, from the repository root, run "dotnet build src/Bravo.Desktop -c Release"';
    if (!existsSync(executable))
        throw new Error(`Could not find Bravo.exe: ${executable}. ${build}.`);
    if (!existsSync(bundle))
        throw new Error(`Could not find the user interface bundle next to Bravo.exe: ${bundle}. ${build}, which copies it there.`);
}

/**
 * Polls `probe` every 100 ms until it returns a value. Throws if the application exits first, or if startSeconds
 * pass, in which case `explain` adds its text to the error message.
 */
async function waitFor<T>(what: string, application: BravoProcess, probe: () => Promise<T | undefined>, explain = async () => ''): Promise<T> {
    const limit = Date.now() + startSeconds * 1000;
    for (; ;) {
        const value = await probe();
        if (value !== undefined) return value;

        if (!application.running)
            throw new Error(`Bravo.exe exited with code ${application.exitCode} before it showed ${what}.`);
        if (Date.now() > limit)
            throw new Error(`Bravo.exe did not show ${what} within ${startSeconds} seconds. ${await explain()}`.trimEnd());

        await delay(100);
    }
}

/**
 * Returns the folder where the fixture creates each test's data folder. os.tmpdir() can return a short 8.3 path,
 * as it does on a GitHub Actions runner, and realpathSync.native converts it to the long path.
 */
function temporaryFolder() {
    return realpathSync.native(os.tmpdir());
}

/** Returns the names of the fixture's data folders that currently exist. */
export async function dataFolders(): Promise<string[]> {
    return (await readdir(temporaryFolder())).filter(name => name.startsWith(dataFolderPrefix)).sort();
}

/**
 * Describes a startup that timed out, for the error message: the main window title, the command lines of the
 * WebView2 browser processes of every Bravo.exe on the machine, and the names of the files in the test's data
 * folder and in the EBWebView folder inside it.
 */
async function describeStart(application: BravoProcess, dataFolder: string): Promise<string> {
    const names = async (folder: string) => (await readdir(folder).catch((): string[] => [])).sort().join(', ') || 'nothing';
    const script = `
        $title = (Get-Process -Id $env:BRAVO_TEST_PID).MainWindowTitle
        $browsers = Get-CimInstance Win32_Process -Filter "Name = 'msedgewebview2.exe'" |
            Where-Object { $_.CommandLine -match 'webview-exe-name=Bravo.exe' -and $_.CommandLine -notmatch ' --type=' } |
            ForEach-Object { $_.CommandLine }
        "The main window of Bravo.exe is titled '$title'. The WebView2 browser processes of Bravo.exe have these command lines: $($browsers -join ' | ')."`;
    const { stdout } = await powershell(script, { BRAVO_TEST_PID: String(application.child.pid) }).catch(error => ({ stdout: String(error) }));
    return `${stdout.trim().replace(/\r?\n/g, ' ')} The data folder contains ${await names(dataFolder)}, and the EBWebView folder of its profile contains ${await names(engineFolder(dataFolder))}.`;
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
 * writes to the EBWebView folder once it's listening. Returns undefined while the file doesn't exist.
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
 * Returns true once the DevTools HTTP endpoint (GET /json/list) lists a page target at the web UI origin. The
 * fixture attaches Playwright only after that.
 */
async function hasPage(port: number): Promise<true | undefined> {
    const targets = <{ type: string, url: string }[]>await (await fetch(`http://127.0.0.1:${port}/json/list`)).json();
    return targets.some(target => target.type === 'page' && target.url.startsWith(pageOrigin)) || undefined;
}

/**
 * Waits up to closeSeconds for the msedgewebview2.exe processes whose command line contains the data folder name,
 * which are the WebView2 processes of one test, and returns the IDs of those still running. They exit shortly
 * after Bravo.exe. The loop runs in one PowerShell process, because starting PowerShell takes most of a second.
 */
async function webViewProcessesAfterWait(dataFolder: string): Promise<number[]> {
    const script = `
        $deadline = (Get-Date).AddSeconds(${closeSeconds})
        do {
            $left = @(Get-CimInstance Win32_Process -Filter "Name = 'msedgewebview2.exe'" |
                Where-Object { $_.CommandLine -and $_.CommandLine.Contains($env:BRAVO_TEST_FOLDER) })
            if ($left.Count -eq 0) { break }
            Start-Sleep -Milliseconds 250
        } while ((Get-Date) -lt $deadline)
        $left | ForEach-Object { $_.ProcessId }`;
    const { stdout } = await powershell(script, { BRAVO_TEST_FOLDER: path.basename(dataFolder) });
    return stdout.split(/\s+/).filter(id => id).map(Number);
}

async function waitForWebViewEnd(dataFolder: string) {
    const left = await webViewProcessesAfterWait(dataFolder);
    if (left.length) {
        await Promise.all(left.map(id => taskkill(['/PID', String(id), '/F']).catch(() => { })));
        throw new Error(`${left.length} WebView2 processes were still running ${closeSeconds} seconds after Bravo.exe exited, so they were terminated.`);
    }
}

/**
 * Closes the application, waits until its WebView2 processes have exited, runs `beforeDelete`, which must not
 * throw, and deletes the data folder. Returns the exit code of Bravo.exe.
 */
async function end(application: BravoProcess | undefined, browser: Browser | undefined, dataFolder: string, beforeDelete: () => Promise<void>): Promise<number | undefined> {
    try {
        return await application?.close();
    } finally {
        // Playwright disconnects only after Bravo.exe has exited
        await browser?.close().catch(() => { });
        try {
            await waitForWebViewEnd(dataFolder);
        } finally {
            await beforeDelete();
            await rm(dataFolder, { recursive: true, force: true, maxRetries: 10 });
        }
    }
}

/**
 * Waits until the page shows the web UI. Throws as soon as the page shows the web UI's startup failure page
 * (view/start-failure.ts) instead, with that page's message, or after startSeconds.
 */
async function waitForStart(page: Page) {
    const startFailure = page.locator('.start-failure');
    await expect(page.locator('#ctrl-theme').or(startFailure).first(), 'The page did not start').toBeVisible({ timeout: startSeconds * 1000 });
    if (await startFailure.isVisible())
        throw new Error(`The page did not start. It shows the startup failure page with the message "${await startFailure.locator('.detail').textContent()}".`);
}

/**
 * Saves the browser context's trace and, if there's a page, a screenshot of it, and attaches both to the test
 * result.
 */
async function keepScreenshotAndTrace(testInfo: TestInfo, context: BrowserContext, page: Page | undefined) {
    if (page) {
        const screenshot = testInfo.outputPath('screenshot.png');
        await page.screenshot({ path: screenshot, timeout: closeSeconds * 1000 });
        testInfo.attachments.push({ name: 'screenshot', path: screenshot, contentType: 'image/png' });
    }

    const trace = testInfo.outputPath('trace.zip');
    await context.tracing.stop({ path: trace });
    testInfo.attachments.push({ name: 'trace', path: trace, contentType: 'application/zip' });
}

/**
 * Attaches a text file to the test result with the page's console messages and requests since its navigation
 * started. On its first startup, the page can send its requests before Playwright attaches and the trace starts,
 * and then the trace doesn't include them. A new DevTools protocol session receives the earlier messages again:
 * Log.enable resends the messages that Chromium logged, such as a failed request with its network error, and
 * Runtime.enable resends the console API messages, such as the error that the web UI logs when its startup fails.
 * The Resource Timing API lists every request since the navigation started, with its response status. The file
 * holds no request headers, so it doesn't contain the API token.
 */
async function keepPageStart(testInfo: TestInfo, page: Page) {
    const session = await page.context().newCDPSession(page);
    const messages: { time: number, text: string }[] = [];
    session.on('Log.entryAdded', ({ entry }) =>
        messages.push({ time: entry.timestamp, text: `${entry.level} ${entry.source} ${entry.url ?? ''} ${entry.text}` }));
    session.on('Runtime.consoleAPICalled', ({ type, args, timestamp }) =>
        messages.push({ time: timestamp, text: `${type} console ${args.map(arg => arg.value ?? arg.description).join(' ')}` }));
    session.on('Runtime.exceptionThrown', ({ exceptionDetails, timestamp }) =>
        messages.push({ time: timestamp, text: `error exception ${exceptionDetails.exception?.description ?? exceptionDetails.text}` }));

    // Chromium sends the earlier messages before it responds to the enable command
    await session.send('Log.enable');
    await session.send('Runtime.enable');

    const { result } = await session.send('Runtime.evaluate', {
        returnByValue: true,
        expression: `performance.getEntriesByType('resource').map(entry => \`+\${Math.round(entry.startTime)} ms \${entry.responseStatus} \${entry.name}\`)`
    });
    await session.detach();

    const text = [
        'The messages of the page since its navigation started, from the Log and Runtime domains of the DevTools protocol:',
        ...messages.sort((first, second) => first.time - second.time).map(message => `${new Date(message.time).toISOString()} ${message.text}`),
        '',
        'The requests of the page since its navigation started, from the Resource Timing API. Response status 0 is a request without a response, such as one that failed with a network error:',
        ...<string[]>result.value
    ].join('\n');
    await testInfo.attach('page-start', { body: text, contentType: 'text/plain' });
}

/**
 * Attaches the files in the host's log folder (BravoApplicationBuilder.LogDirectoryName in
 * src/Bravo.Desktop/Hosting/BravoApplicationBuilder.cs), which are the application's log files, to the test result.
 */
async function keepHostLog(testInfo: TestInfo, dataFolder: string) {
    const folder = path.join(dataFolder, 'Logs');
    for (const name of await readdir(folder).catch((): string[] => []))
        await testInfo.attach(`Logs/${name}`, { path: path.join(folder, name), contentType: 'text/plain' });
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

/** The options for one run of the application. The bravo fixture takes them from the test's fixture options. */
export interface RunOptions {
    webView: WebViewSettings
    updateFeed: string | null
    settingsFile: string | null
    policies: PolicyValues | null
    proxyServer: TestProxyKind | null
    telemetry: boolean
    /** Browser arguments that the WebView2 control gets after the one that opens the DevTools protocol port. */
    browserArguments?: string[]
}

/** The maximum time that runApplication needs to start and close the application. */
export const runTimeout = (2 * startSeconds + 3 * closeSeconds) * 1000;

/**
 * Starts the application, runs `body` with it, and closes it. This is the bravo fixture. A test calls it directly
 * only to observe a failed startup, which the fixture reports as a test failure.
 *
 * When the test fails, the fixture attaches the trace and a screenshot to the test result. When the startup
 * fails, it attaches whatever it can still read from that startup: the trace and a screenshot if Playwright
 * attached to a page, that page's console messages and requests (keepPageStart), and the host log (keepHostLog).
 */
export async function runApplication(options: RunOptions, testInfo: TestInfo, body: (bravo: Bravo) => Promise<void>) {
    const { webView, updateFeed, settingsFile, policies, proxyServer, telemetry, browserArguments } = options;
    checkBuild();

    const dataFolder = await mkdtemp(path.join(temporaryFolder(), dataFolderPrefix));

    let feed: UpdateFeedServer | undefined;
    let testProxy: TestProxyServer | undefined;
    let ingestion: TestIngestion | undefined;
    let policyKey: PolicyKey | undefined;
    let application: BravoProcess | undefined;
    let browser: Browser | undefined;
    let page: Page | undefined;
    let pageStarted = false;
    let failure: unknown;
    try {
        if (proxyServer !== null && settingsFile !== null)
            throw new Error('A test sets the proxyServer option or the settings file, not both.');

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
        const started = new BravoProcess(args, await webView.give(browserArguments));
        application = started;

        const port = await waitFor('the DevTools protocol', started, () => readDevToolsPort(dataFolder), () => describeStart(started, dataFolder));
        await waitFor('its page', started, () => hasPage(port));

        // connectOverCDP has lower fidelity than a connection over the Playwright protocol, so a Playwright
        // feature may not work on this page:
        // https://playwright.dev/docs/api/class-browsertype#browser-type-connect-over-cdp
        browser = await chromium.connectOverCDP(`http://127.0.0.1:${port}`);
        const attached = browser.contexts()[0];

        // The fixture records the trace itself (the trace option in playwright.config.ts is off) and keeps it
        // only when the test fails. The trace starts as soon as Playwright attaches, so that it also records the
        // rest of the startup. A trace contains the request headers, and therefore the API token. The token is
        // valid only for this Bravo.exe process, which exits at the end of the test.
        await attached.tracing.start({ title: testInfo.title, screenshots: true, snapshots: true });

        // /json/list reports the URL that the first navigation is loading, and page.url() the URL of the last
        // committed navigation. On a slow first startup, the two differ for a while, so wait until Playwright
        // reports the page at the web UI origin.
        page = await waitFor('its page to Playwright', started,
            async () => attached.pages().find(candidate => candidate.url().startsWith(pageOrigin)),
            async () => `Playwright reports these pages: ${attached.pages().map(candidate => candidate.url()).join(', ') || 'none'}.`);

        await page.setViewportSize(pageSize);

        // Playwright emulates the light color scheme by default. Without the emulation, the page has the
        // prefers-color-scheme that the host sets on the WebView2 profile from the user's theme.
        await page.emulateMedia({ colorScheme: null });

        // Read only the base URL, so that no test reads the API token
        const address = await page.evaluate(() => (<PageWithHost><unknown>window).bravoHost.address);
        const bravo = new Bravo(page, address, dataFolder, testProxy, ingestion);

        await waitForStart(page);
        pageStarted = true;

        await body(bravo);

        if (testInfo.status !== testInfo.expectedStatus)
            await keepScreenshotAndTrace(testInfo, attached, page);
        else
            await attached.tracing.stop();

    } catch (error) {
        failure = error;
    }

    // Anything the fixture couldn't keep from a failed startup is added to the test error instead of replacing it
    const notKept: string[] = [];
    const keep = async (what: string, action: () => Promise<void>) => {
        try {
            await action();
        } catch (error) {
            notKept.push(`The fixture could not save ${what}: ${error instanceof Error ? error.message : String(error)}`);
        }
    };

    const startFailed = (failure !== undefined && !pageStarted);
    const attached = browser?.contexts()[0];
    if (startFailed && attached) {
        // Until Playwright reports the page at the web UI origin, the browser context can have another page
        const shown = page ?? attached.pages()[0];
        if (shown)
            await keep('the console messages and requests of the page', () => keepPageStart(testInfo, shown));
        await keep('the screenshot and the trace', () => keepScreenshotAndTrace(testInfo, attached, shown));
    }

    let code: number | undefined;
    try {
        code = await end(application, browser, dataFolder, async () => {
            if (startFailed)
                await keep('the host log', () => keepHostLog(testInfo, dataFolder));
        });
    } finally {
        await feed?.close();
        await testProxy?.close();
        await ingestion?.close();
        await policyKey?.remove();
        await webView.takeBack();
    }

    if (failure instanceof Error) {
        // Add the exit code of Bravo.exe to the test error, because it shows how the application ended
        if (code !== undefined)
            failure.message += `\nBravo.exe ended with code ${code}.`;
        for (const message of notKept)
            failure.message += `\n${message}`;
    }
    if (failure)
        throw failure;

    expect(code, 'The exit code of Bravo.exe after the fixture closed it the way a user does').toBe(0);
}

export const test = base.extend<{ bravo: Bravo, updateFeed: string | null, settingsFile: string | null, policies: PolicyValues | null, proxyServer: TestProxyKind | null, telemetry: boolean }, { webView: WebViewSettings }>({

    // The text of the update feed that the application reads from a test server. The default is the feed for
    // release 1.0.14, which is older than any build. With null, the application has no update feed, and its
    // update check fails.
    updateFeed: [releasedFeed, { option: true }],

    // The text of the settings file that the fixture writes to the data folder before it starts the
    // application. With null, the default, the data folder has no settings file.
    settingsFile: [null, { option: true }],

    // The policy values that the application reads at startup, by policy name. With null, the default, the
    // application reads no policy key.
    policies: [null, { option: true }],

    // The behavior of the test proxy server: "answers" responds to every request with the update feed, "asks"
    // responds with status 407. The fixture writes a settings file that sets the server as the custom proxy,
    // so a test sets this option or settingsFile, not both. With null, the default, the test has no proxy
    // server.
    proxyServer: [null, { option: true }],

    // Whether the application sends telemetry to a test ingestion endpoint. By default, it sends none.
    telemetry: [false, { option: true }],

    // How the WebView2 control gets the remote debugging argument. It's chosen once per worker and written to
    // the run output.
    webView: [async ({ }, use) => {
        const webView = await chooseWebViewSettings();
        console.log(`The webview of Bravo.exe gets the DevTools port from ${webView.source}.`);
        await use(webView);
    }, { scope: 'worker' }],

    // The fixture has its own timeout for starting and closing the application, separate from the test timeout
    bravo: [async ({ webView, updateFeed, settingsFile, policies, proxyServer, telemetry }, use, testInfo) => {
        await runApplication({ webView, updateFeed, settingsFile, policies, proxyServer, telemetry }, testInfo, use);
    }, { timeout: runTimeout }]
});

export { expect };

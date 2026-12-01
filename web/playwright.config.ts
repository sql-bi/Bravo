import path from 'node:path';
import { defineConfig } from '@playwright/test';

// Configuration of the window tests: the Playwright tests in window-tests/, which run against the web UI in the
// main window of Bravo.exe. For each test, the fixture in window-tests/bravo.ts starts the application and
// attaches Playwright to its WebView2 control over the Chrome DevTools Protocol.
const output = path.join(__dirname, '..', 'artifacts', 'window-tests');

export default defineConfig({
    testDir: 'window-tests',

    // A window test is a *.spec.ts file. The default pattern also matches *.test.ts, the file name pattern of
    // the Vitest unit tests.
    testMatch: '**/*.spec.ts',

    // One test at a time. Bravo is a single-instance application: while the Bravo.exe of one test runs, the
    // Bravo.exe of a second test would hand its start over to it and exit.
    workers: 1,
    fullyParallel: false,
    forbidOnly: !!process.env.CI,

    // No retry: a flaky test is a defect to fix, and a retry would hide it
    retries: 0,

    timeout: 60_000,

    // On a GitHub Actions runner, deletes the WebView2 machine policy that a test wrote and did not delete
    // (window-tests/webview-settings.ts)
    globalTeardown: './window-tests/global-teardown.ts',

    outputDir: path.join(output, 'results'),
    reporter: process.env.CI
        ? [['list'], ['html', { outputFolder: path.join(output, 'report'), open: 'never' }]]
        : [['list']],

    // The fixture records the trace of each test itself, with context.tracing, and keeps it only when the test
    // fails
    use: {
        trace: 'off'
    }
});

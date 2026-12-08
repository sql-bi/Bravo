import path from 'node:path';
import { defineConfig } from '@playwright/test';

// Configuration for the window tests, the Playwright tests in window-tests/ that run against the web UI in the
// main window of Bravo.exe. For each test, the fixture in window-tests/bravo.ts starts the application and
// attaches Playwright to its WebView2 control over the Chrome DevTools Protocol.
const output = path.join(__dirname, '..', 'artifacts', 'window-tests');

export default defineConfig({
    testDir: 'window-tests',

    // A window test is a *.spec.ts file. The default pattern also matches *.test.ts, the file name pattern for
    // the Vitest unit tests.
    testMatch: '**/*.spec.ts',

    // One test at a time. On a GitHub Actions runner, every test writes and then deletes the same WebView2 machine
    // policy value for Bravo.exe (window-tests/webview-settings.ts), so two tests can't run side by side.
    workers: 1,
    forbidOnly: !!process.env.CI,

    // Don't retry, because a flaky test is a defect to fix and a retry would hide it
    retries: 0,

    timeout: 60_000,

    // On CI, end the run before the job timeout cancels the job, so that the step that uploads the report of the
    // failed tests still runs
    globalTimeout: process.env.CI ? 10 * 60_000 : 0,

    // On a GitHub Actions runner, deletes any WebView2 machine policy that a test wrote and didn't delete
    // (window-tests/webview-settings.ts)
    globalTeardown: './window-tests/global-teardown.ts',

    outputDir: path.join(output, 'results'),
    reporter: process.env.CI
        ? [['list'], ['html', { outputFolder: path.join(output, 'report'), open: 'never' }]]
        : [['list']],

    // The fixture records each test's trace itself, with context.tracing, and keeps it only when the test
    // fails
    use: {
        trace: 'off'
    }
});

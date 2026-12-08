import path from 'node:path';
import { defineConfig } from '@playwright/test';
import windowTests from './playwright.config';

// Configuration for taking the screenshots that "npm run screens" compares between two builds of the bundle
// (window-tests/screens.mts). It's the window test configuration limited to one file, take-screens.ts, which
// uses the same fixture. Only "npm run screens -- take <name>" runs it; "npm run test:window" and CI don't.
export default defineConfig({
    ...windowTests,
    testMatch: 'take-screens.ts',
    // The trace and the failure screenshot of a failed run go to a separate folder, not to the folder with the
    // screenshots being compared
    outputDir: path.join(__dirname, '..', 'artifacts', 'window-tests', 'screens-results'),
    reporter: [['list']]
});

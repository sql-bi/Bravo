import path from 'node:path';
import { defineConfig } from '@playwright/test';
import windowTests from './playwright.config';

// Configuration for taking the screenshots that "npm run screens" compares between two builds of the bundle
// (window-tests/screens.mts). It is the configuration of the window tests with one file, take-screens.ts, which
// uses the same fixture. Only "npm run screens -- take <name>" runs it: "npm run test:window" and CI do not.
export default defineConfig({
    ...windowTests,
    testMatch: 'take-screens.ts',
    // The trace and the failure screenshot of a failed run go to a folder of their own, not to the folder of
    // the screenshots that are compared
    outputDir: path.join(__dirname, '..', 'artifacts', 'window-tests', 'screens-results'),
    reporter: [['list']]
});

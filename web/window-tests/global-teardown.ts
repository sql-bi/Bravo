import { removeLeftPolicies } from './webview-settings';

// The globalTeardown of playwright.config.ts. Playwright runs it once after all the window tests, even when a
// test failed
export default async function globalTeardown() {
    await removeLeftPolicies();
}

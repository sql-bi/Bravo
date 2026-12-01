import { mkdir } from 'node:fs/promises';
import path from 'node:path';
import { type Bravo, expect, featureNotAvailable, test } from './bravo';
import { chooseOption, closeOptions } from './options';

// Takes the screenshots that "npm run screens" compares between two builds of the bundle (screens.mts). It uses
// the fixture of the window tests but is not a window test: only "npm run screens -- take <name>" runs it, with
// playwright.screens.config.ts, and passes the output folder in the BRAVO_SCREENS_FOLDER environment variable.
// Each theme is a test of its own, so each has its own application, which starts with the Auto theme.

const folder = process.env.BRAVO_SCREENS_FOLDER;

/** The sections of the options dialog, in the order of its menu. Each one gets a screenshot. */
const sections = ['general', 'formatting', 'proxy', 'telemetry', 'dev', 'about'];

const themes = ['Dark', 'Light'];

/**
 * Writes a screenshot of the page to `<theme>-<name>.png`. It first waits until the fonts of the page are loaded
 * and two animation frames have passed since the last change: an earlier screenshot can contain part of the
 * previous frame.
 */
async function take(bravo: Bravo, theme: string, name: string) {
    const { page } = bravo;
    await page.evaluate(async () => {
        await document.fonts.ready;
        await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));
    });
    await page.screenshot({
        path: path.join(folder, `${theme.toLowerCase()}-${name}.png`),
        animations: 'disabled'
    });
}

test.beforeAll(async () => {
    if (!folder)
        throw new Error('The folder of the screens is not given: run "npm run screens -- take <name>".');
    await mkdir(folder, { recursive: true });
});

for (const theme of themes) {
    test(`the screens of the theme ${theme}`, async ({ bravo }) => {
        const { page } = bravo;
        const colorSchemeIsDark = () => page.evaluate(() => matchMedia('(prefers-color-scheme: dark)').matches);

        await page.locator('#ctrl-options').click();
        expect((await chooseOption(bravo, 'theme', theme)).status()).toBe(200);
        await closeOptions(bravo);
        await expect.poll(colorSchemeIsDark).toBe(theme === 'Dark');

        await take(bravo, theme, 'welcome');

        await page.locator('#ctrl-options').click();
        for (const section of sections) {
            await page.locator(`#dialog-options #item-${section}`).click();
            await expect(page.locator(`#dialog-options #body-${section}`)).toBeVisible();
            await take(bravo, theme, `options-${section}`);
        }
        await closeOptions(bravo);

        // Opening a VPAX file from the welcome page calls a feature that has no route in the host API yet, so
        // the web UI shows its error page
        await page.locator('.quick-open-vpax').click();
        await page.locator('#dialog-connect input.file-browser').setInputFiles({
            name: 'Model.vpax',
            mimeType: 'application/octet-stream',
            buffer: Buffer.alloc(0)
        });
        await expect(page.locator('.error-scene .message')).toHaveText(featureNotAvailable);
        await take(bravo, theme, 'error');

        await page.locator('#ctrl-options').click();
        await page.locator('#dialog-options #item-telemetry').click();
        expect((await chooseOption(bravo, 'diagnosticlevel', 'Basic')).status()).toBe(200);
        await closeOptions(bravo);
        await expect(page.locator('#diagnostics')).toBeVisible();

        // The diagnostics pane shows the time of each log record, which differs in every run. Replace each
        // time with 00:00:00, so that the screenshots of two runs can be equal.
        await page.locator('#diagnostics .timestamp').evaluateAll(times => times.forEach(time => time.textContent = '00:00:00'));
        await take(bravo, theme, 'diagnostics');
    });
}

import { expect, test } from './bravo';
import { chooseOption, openOptions } from './options';

test('a change of the theme is saved, and the page and its color scheme follow it', async ({ bravo }) => {
    const { page } = bravo;
    const colorSchemeIsDark = () => page.evaluate(() => matchMedia('(prefers-color-scheme: dark)').matches);
    const pageIsDark = () => page.locator('body').evaluate(body => body.classList.contains('dark'));

    // The theme is Auto at the start, so the page follows prefers-color-scheme, which the host sets on the
    // WebView2 profile. The fixture has just turned off the color scheme emulation of Playwright, and the
    // change event of the media query can reach the page after this line: poll for the class of the body.
    const wasDark = await colorSchemeIsDark();
    await expect.poll(pageIsDark).toBe(wasDark);

    // Choose the theme that the page does not have, so that the test does not depend on the color mode of
    // Windows
    const theme = wasDark ? 'Light' : 'Dark';
    await openOptions(bravo, 'general');
    const saved = await chooseOption(bravo, 'theme', theme);

    expect(saved.status()).toBe(200);
    expect(await saved.json()).toMatchObject({ theme: theme });
    expect(await pageIsDark()).toBe(!wasDark);

    // When the options are saved, the host sets the preferred color scheme of the WebView2 profile to the new
    // theme
    await expect.poll(colorSchemeIsDark).toBe(!wasDark);
});

test('the diagnostic level Basic shows the diagnostics pane', async ({ bravo }) => {
    const diagnostics = bravo.page.locator('#diagnostics');
    await expect(diagnostics).toBeHidden();

    await openOptions(bravo, 'telemetry');
    const saved = await chooseOption(bravo, 'diagnosticlevel', 'Basic');

    expect(saved.status()).toBe(200);
    expect(await saved.json()).toMatchObject({ diagnosticLevel: 'Basic' });
    await expect(diagnostics).toBeVisible();
});

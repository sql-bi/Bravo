import { expect, test } from './bravo';
import { chooseOption, closeOptions, openOptions, optionsSaved } from './options';

test('a theme change is saved, and the page and its color scheme follow it', async ({ bravo }) => {
    const { page } = bravo;
    const colorSchemeIsDark = () => page.evaluate(() => matchMedia('(prefers-color-scheme: dark)').matches);
    const pageIsDark = () => page.locator('body').evaluate(body => body.classList.contains('dark'));

    // The theme is Auto at startup, so the page follows prefers-color-scheme, which the host sets on the
    // WebView2 profile. The fixture has just turned off Playwright's color scheme emulation, and the media
    // query's change event can reach the page after this line, so poll for the body class.
    const wasDark = await colorSchemeIsDark();
    await expect.poll(pageIsDark).toBe(wasDark);

    // Choose the theme that the page doesn't have, so that the test doesn't depend on the Windows color
    // mode
    const theme = wasDark ? 'Light' : 'Dark';
    await openOptions(bravo, 'general');
    const saved = await chooseOption(bravo, 'theme', theme);

    expect(saved.status()).toBe(200);
    expect(await saved.json()).toMatchObject({ theme: theme });
    expect(await pageIsDark()).toBe(!wasDark);

    // When the options are saved, the host sets the WebView2 profile's preferred color scheme to the new
    // theme
    await expect.poll(colorSchemeIsDark).toBe(!wasDark);
});

test('the Basic diagnostic level shows the diagnostics pane', async ({ bravo }) => {
    const diagnostics = bravo.page.locator('#diagnostics');
    await expect(diagnostics).toBeHidden();

    await openOptions(bravo, 'telemetry');
    const saved = await chooseOption(bravo, 'diagnosticlevel', 'Basic');

    expect(saved.status()).toBe(200);
    expect(await saved.json()).toMatchObject({ diagnosticLevel: 'Basic' });
    await expect(diagnostics).toBeVisible();
});

// selectOption changes the value without clicking the drop-down, as the keyboard does
test('a diagnostic level chosen in the diagnostics pane is saved', async ({ bravo }) => {
    await openOptions(bravo, 'telemetry');
    await chooseOption(bravo, 'diagnosticlevel', 'Basic');
    await closeOptions(bravo);

    const saved = optionsSaved(bravo);
    await bravo.page.locator('#diagnostics select.diagnostic-level').selectOption('Verbose');

    expect((await saved).status()).toBe(200);
    expect(await (await saved).json()).toMatchObject({ diagnosticLevel: 'Verbose' });
});

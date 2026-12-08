import { type Bravo, expect, featureNotAvailable, test } from './bravo';
import { chooseOption, closeOptions, openOptions, optionsSaved, showSection } from './options';

/**
 * Returns a settings file as 1.0.14 writes it, with CRLF line endings, with `values` in place of the defaults. It
 * includes `updateChannel`, a member that 1.1.0 doesn't recognize.
 */
function settingsFileOf1014(values: Record<string, unknown>): string {
    const settings: Record<string, unknown> = {
        telemetryEnabled: true, diagnosticLevel: 0, updateChannel: 0, updateCheckEnabled: true, theme: 0, proxy: null,
        useSystemBrowserForAuthentication: false, customTemplatesEnabled: true, customOptions: null, ...values
    };
    return JSON.stringify(settings, null, 2).replace(/\n/g, '\r\n');
}

// The Dark theme (2) and the Basic diagnostic level (1)
const fileOf1014 = settingsFileOf1014({ diagnosticLevel: 1, theme: 2 });

// Two date templates of the user, which the page keeps in customOptions. Type 0 is a user template. Neither has a
// workspace, like a template that the user added with Browse.
const contosoTemplate = { type: 0, path: 'C:\\Users\\jdoe\\Documents\\Bravo\\Contoso.package.json', name: 'Contoso fiscal calendar', hasWorkspace: false, hasPackage: true };
const fabrikamTemplate = { type: 0, path: 'C:\\Users\\jdoe\\Documents\\Bravo\\Fabrikam.package.json', name: 'Fabrikam calendar', hasWorkspace: false, hasPackage: true };

function fileWithTemplates(...templates: object[]): string {
    return settingsFileOf1014({ customOptions: { sidebarCollapsed: false, locale: 'en-US', templates: templates } });
}

function templateRow(bravo: Bravo, name: string) {
    return bravo.page.locator('#dialog-options .templates-table .tabulator-row', { hasText: name });
}

const readFailure = 'Unable to read the settings: the default ones are used.';

test.describe('a 1.0.14 settings file', () => {

    test.use({ settingsFile: fileOf1014 });

    test('gives the page its settings at startup', async ({ bravo }) => {
        const { page } = bravo;

        await expect(page.locator('#diagnostics')).toBeVisible();
        await expect(page.locator('#notification-sidebar .item', { hasText: readFailure })).toHaveCount(0);

        // The options dialog shows the theme from the settings file, regardless of the Windows color mode
        await openOptions(bravo, 'general');
        await expect(page.locator('#dialog-options #theme select.listener')).toHaveValue('Dark');
        await closeOptions(bravo);
    });

    test('is replaced on a change in a format that 1.0.14 reads, and keeps the member that this version doesn\'t recognize', async ({ bravo }) => {
        await openOptions(bravo, 'general');
        const saved = await chooseOption(bravo, 'theme', 'Light');
        expect(saved.status()).toBe(200);

        // The host responds to PUT /options after it has replaced the settings file, so the file can be read
        // now. An enum is still a number in the file, which is the format that 1.0.14 reads.
        const file = JSON.parse(await bravo.readSettingsFile());
        expect(file).toMatchObject({ theme: 1, diagnosticLevel: 1, updateChannel: 0, proxy: { type: 1 } });
    });
});

test.describe('a 1.0.14 settings file with a date template', () => {

    const file = fileWithTemplates(contosoTemplate);
    test.use({ settingsFile: file });

    // The host has no route for date templates yet, so the page can't verify the template. It still shows it,
    // and showing the options saves nothing.
    test('keeps the template when the options show it', async ({ bravo }) => {
        await openOptions(bravo, 'dev');
        await expect(templateRow(bravo, contosoTemplate.name)).toHaveCount(1);
        await closeOptions(bravo);

        expect(bravo.hostRequests()).not.toContain('PUT /options');
        expect(await bravo.readSettingsFile()).toBe(file);
    });

    test('keeps the template as it was stored when its folder can\'t be opened', async ({ bravo }) => {
        const { page } = bravo;
        await openOptions(bravo, 'dev');
        await templateRow(bravo, contosoTemplate.name).locator('.show-folder').click();
        await expect(page.locator('#dialog-error')).toContainText(featureNotAvailable);
        await page.locator('#dialog-error footer .button').click();

        // The next change saves every option, the stored templates included
        await showSection(bravo, 'general');
        const saved = await chooseOption(bravo, 'theme', 'Dark');
        expect(saved.status()).toBe(200);
        expect(JSON.parse(await bravo.readSettingsFile()).customOptions.templates).toEqual([contosoTemplate]);
    });
});

test.describe('a 1.0.14 settings file with two date templates', () => {

    test.use({ settingsFile: fileWithTemplates(contosoTemplate, fabrikamTemplate) });

    test('loses only the template that the user removes', async ({ bravo }) => {
        const { page } = bravo;
        await openOptions(bravo, 'dev');
        await templateRow(bravo, fabrikamTemplate.name).locator('.remove-template').click();
        const saved = optionsSaved(bravo);
        await page.locator('#dialog-confirm-remove-template footer .button[data-action="ok"]').click();
        expect((await saved).status()).toBe(200);

        await expect(templateRow(bravo, contosoTemplate.name)).toHaveCount(1);
        await expect(templateRow(bravo, fabrikamTemplate.name)).toHaveCount(0);
        expect(JSON.parse(await bravo.readSettingsFile()).customOptions.templates).toEqual([contosoTemplate]);
    });
});

test.describe('a settings file that isn\'t JSON', () => {

    test.use({ settingsFile: 'not JSON' });

    test('leaves the defaults in effect, is reported to the user, and stays as it is until a change', async ({ bravo }) => {
        const { page } = bravo;

        await expect(page.locator('#notification-sidebar .item', { hasText: readFailure })).toHaveCount(1);
        await expect(page.locator('#diagnostics')).toBeHidden();
        expect(await bravo.readSettingsFile()).toBe('not JSON');
    });
});

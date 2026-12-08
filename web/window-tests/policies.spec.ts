import { type Bravo, expect, test } from './bravo';
import { chooseOption, openOptions, type OptionsSection, showSection } from './options';

// The tests use the 1.0.x policy names, with the values that the administrative templates write. The web UI
// reads the policies when it starts and disables the options that they control. The settings file keeps the
// user's choices.

const policyNotice = 'This option is managed by your organization.';

// Returns the text of a settings file in which the user enabled every option that the policies in these tests
// control, except the update check, which the caller sets
function settingsOf(updateCheckEnabled: boolean) {
    return JSON.stringify({
        telemetryEnabled: true,
        updateCheckEnabled,
        useSystemBrowserForAuthentication: true,
        customTemplatesEnabled: true
    });
}

/**
 * Reloads the page and returns the host API requests that the page sent as it started, up to the first GET
 * /events. The web UI sends GET /events after its update check, so the list includes GET /releases/latest if the
 * page checked for an update at startup.
 */
async function requestsOfAStart(bravo: Bravo): Promise<string[]> {
    bravo.clear();
    await bravo.page.reload();
    await expect.poll(() => bravo.hostRequests()).toContain('GET /events');
    return bravo.hostRequests();
}

/**
 * Expects a toggle in the section that the options dialog shows to be disabled, to have the value `on`, and to
 * show the policy notice.
 */
async function expectSwitchLocked(bravo: Bravo, section: OptionsSection, option: string, on: boolean) {
    const control = bravo.page.locator(`#dialog-options #body-${section} #${option}`);
    await expect(control.locator('input.listener')).toBeDisabled();
    await expect(control.locator('input.listener')).toBeChecked({ checked: on });
    await expect(control.locator('.policy-notice')).toHaveText(policyNotice);
}

/** The same for the update check toggle in the About section, which has its own markup. */
async function expectUpdateCheckLocked(bravo: Bravo, on: boolean) {
    const about = bravo.page.locator('#dialog-options #body-about');
    await expect(about.locator('.auto-check-option input')).toBeDisabled();
    await expect(about.locator('.auto-check-option input')).toBeChecked({ checked: on });
    await expect(about.locator('.policy-notice')).toHaveText(policyNotice);
}

test.describe('policies that turn the switches off', () => {

    test.use({
        settingsFile: settingsOf(true),
        policies: { TelemetryEnabled: 0, UpdateCheckEnabled: 0, UseSystemBrowserForAuthentication: 0, CustomTemplatesEnabled: 0 }
    });

    test('are read at startup, which then doesn\'t check for updates', async ({ bravo }) => {
        const requests = await requestsOfAStart(bravo);

        expect(requests).toContain('GET /policies');
        expect(requests).not.toContain('GET /releases/latest');
    });

    test('lock the options off and say why', async ({ bravo }) => {
        await openOptions(bravo, 'telemetry');
        await expectSwitchLocked(bravo, 'telemetry', 'telemetryenabled', false);
        await showSection(bravo, 'general');
        await expectSwitchLocked(bravo, 'general', 'usesystembrowserforauthentication', false);
        await showSection(bravo, 'dev');
        await expectSwitchLocked(bravo, 'dev', 'customtemplatesenabled', false);

        // The About section shows no update status and its update check toggle is disabled, so the user can
        // neither check for an update nor enable the check
        await showSection(bravo, 'about');
        await expectUpdateCheckLocked(bravo, false);
        await expect(bravo.page.locator('#dialog-options #body-about .update-status')).toHaveCount(0);
        expect(bravo.hostRequests()).not.toContain('GET /releases/latest');
    });

    test('keep the user\'s choices in the settings file', async ({ bravo }) => {
        await openOptions(bravo, 'general');
        const saved = await chooseOption(bravo, 'theme', 'Dark');
        expect(saved.status()).toBe(200);

        const file = JSON.parse(await bravo.readSettingsFile());
        expect(file).toMatchObject({ theme: 2, telemetryEnabled: true, updateCheckEnabled: true, useSystemBrowserForAuthentication: true, customTemplatesEnabled: true });
    });
});

test.describe('a policy that turns the update check on', () => {

    test.use({ settingsFile: settingsOf(false), policies: { UpdateCheckEnabled: 1 } });

    test('makes startup check for updates, even though the user turned the check off', async ({ bravo }) => {
        expect(await requestsOfAStart(bravo)).toContain('GET /releases/latest');
    });

    test('locks the option on and leaves the other ones to the user', async ({ bravo }) => {
        await openOptions(bravo, 'about');
        await expectUpdateCheckLocked(bravo, true);
        await expect(bravo.page.locator('#dialog-options #body-about .update-status .up-to-date')).toBeVisible();

        await showSection(bravo, 'telemetry');
        const telemetry = bravo.page.locator('#dialog-options #body-telemetry #telemetryenabled');
        await expect(telemetry.locator('input.listener')).toBeEnabled();
        await expect(telemetry.locator('.policy-notice')).toHaveCount(0);
    });
});

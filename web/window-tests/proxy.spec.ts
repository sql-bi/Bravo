import { type Bravo, expect, test } from './bravo';
import { openOptions, showSection } from './options';

// Tests of the proxy options: a custom proxy server and its credentials. The proxy server is the test proxy
// server (test-proxy.ts), which the host uses as it would use any proxy server. No test shows the Windows
// credential dialog or changes the Windows Credential Manager: a credential test fulfills the two credential
// requests in place of the host (bravo.answerProxyCredentialRequests) and uses no proxy server.

const credentialsAsked = 'The proxy server of your network asks for a user name and a password. Enter them in the proxy options.';
const restartNotice = 'Changes to the proxy server, its address and its exclusions take effect the next time you start Bravo.';

const promptRequest = 'POST /network/proxy-credentials/prompt';
const deleteRequest = 'DELETE /network/proxy-credentials';

/** The custom credentials toggle: its input, which holds the state, and its slider, which a user clicks. */
function customCredentials(bravo: Bravo) {
    const option = bravo.page.locator('#dialog-options #proxy-usedefaultcredentials');
    return { input: option.locator('input.listener'), slider: option.locator('.slider') };
}

test.describe('a proxy server that asks for credentials', () => {

    test.use({ proxyServer: 'asks' });

    test('is told at the start and by the update check of the options', async ({ bravo }) => {
        const { page } = bravo;
        const notification = page.locator('#notification-sidebar .item', { hasText: credentialsAsked });
        await expect(notification).toHaveCount(1);

        // The link of the notification opens the proxy options
        await page.locator('#ctrl-notifications').click();
        await notification.locator('.actions .link').click();
        await expect(page.locator('#dialog-options #body-proxy')).toBeVisible();

        await showSection(bravo, 'about');
        await expect(page.locator('#dialog-options .update-status .notice')).toHaveText(credentialsAsked);
    });
});

test.describe('a proxy server that answers', () => {

    test.use({ proxyServer: 'answers' });

    test('is the way of the update check to the update feed', async ({ bravo }) => {
        await openOptions(bravo, 'about');

        await expect(bravo.page.locator('#dialog-options .update-status .up-to-date')).toHaveText('Bravo is up to date');
        expect(bravo.proxy.requests.length).toBeGreaterThan(0);
    });
});

test('the proxy options say when a change of the proxy server applies', async ({ bravo }) => {
    await openOptions(bravo, 'proxy');

    await expect(bravo.page.locator('#dialog-options #body-proxy .option-notice')).toHaveText(restartNotice);
});

test('custom credentials are asked for when the user turns them on, and are on once the user has entered them', async ({ bravo }) => {
    const { input, slider } = customCredentials(bravo);
    await openOptions(bravo, 'proxy');

    // As a user who cancels the Windows credential dialog
    await bravo.answerProxyCredentialRequests(false);
    await slider.click();
    await expect.poll(() => bravo.hostRequests()).toContain(promptRequest);
    await expect(input).not.toBeChecked();

    // As a user who enters credentials in the dialog
    await bravo.answerProxyCredentialRequests(true);
    const saved = bravo.page.waitForResponse(response =>
        response.url() === `${bravo.address}/options` && response.request().method() === 'PUT');
    await slider.click();

    expect(await (await saved).json()).toMatchObject({ proxy: { useDefaultCredentials: false } });
    await expect(input).toBeChecked();
});

test.describe('custom credentials that the user chose before', () => {

    test.use({ settingsFile: JSON.stringify({ proxy: { type: 1, useDefaultCredentials: false, bypassOnLocal: true } }) });

    test('are asked for again by their link, stay until the user confirms, and are then forgotten', async ({ bravo }) => {
        const { input, slider } = customCredentials(bravo);
        const confirm = bravo.page.locator('#dialog-confirm-delete-proxy-cred');
        await bravo.answerProxyCredentialRequests(true);
        await openOptions(bravo, 'proxy');

        await bravo.page.locator('#dialog-options .edit-proxy-credentials').click();
        await expect.poll(() => bravo.hostRequests()).toContain(promptRequest);
        await expect(input).toBeChecked();

        await slider.click();
        await confirm.locator('.button[data-action="cancel"]').click();
        await expect(input).toBeChecked();

        await slider.click();
        await confirm.locator('.button[data-action="ok"]').click();
        await expect.poll(() => bravo.hostRequests()).toContain(deleteRequest);
        await expect(input).not.toBeChecked();
    });
});

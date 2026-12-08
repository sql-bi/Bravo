import { expect, featureNotAvailable, test } from './bravo';

test('a feature that has no route yet says so and sends no request to the host', async ({ bravo }) => {
    const { page } = bravo;
    bravo.clear();

    // Open a VPAX file from the welcome page, because reading the model is a call that has no route in the host
    // API yet
    await page.locator('.quick-open-vpax').click();
    await page.locator('#dialog-connect input.file-browser').setInputFiles({
        name: 'Model.vpax',
        mimeType: 'application/octet-stream',
        buffer: Buffer.alloc(0)
    });

    await expect(page.locator('.error-scene .message')).toHaveText(featureNotAvailable);

    // Exclude GET /events, because the web UI long-polls the host events all the time, whatever the user does
    expect(bravo.hostRequests().filter(request => request !== 'GET /events')).toEqual([]);
});

test('the error page opens the diagnostics pane, which then reads the host log', async ({ bravo }) => {
    const { page } = bravo;
    await page.locator('.quick-open-vpax').click();
    await page.locator('#dialog-connect input.file-browser').setInputFiles({
        name: 'Model.vpax',
        mimeType: 'application/octet-stream',
        buffer: Buffer.alloc(0)
    });
    await expect(page.locator('.error-scene .message')).toHaveText(featureNotAvailable);

    // The diagnostic level is None at startup, so the page doesn't read the host log until the link turns it on
    expect(bravo.hostRequests()).not.toContain('GET /log');
    await page.locator('.error-scene .show-diagnostics').click();

    await expect(page.locator('#diagnostics')).toBeVisible();
    await expect.poll(() => bravo.hostRequests(), { timeout: 15_000 }).toContain('GET /log');
});

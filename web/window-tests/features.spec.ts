import { expect, featureNotAvailable, test } from './bravo';

test('a feature that has no route yet says so, and asks nothing of the host', async ({ bravo }) => {
    const { page } = bravo;
    bravo.clear();

    // Open a VPAX file from the welcome page: reading the model is a call that has no route in the host API yet
    await page.locator('.quick-open-vpax').click();
    await page.locator('#dialog-connect input.file-browser').setInputFiles({
        name: 'Model.vpax',
        mimeType: 'application/octet-stream',
        buffer: Buffer.alloc(0)
    });

    await expect(page.locator('.error-scene .message')).toHaveText(featureNotAvailable);

    // GET /events is excluded: the web UI long-polls the host events all the time, whatever the user does
    expect(bravo.hostRequests().filter(request => request !== 'GET /events')).toEqual([]);
});

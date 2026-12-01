import { expect, pageSize, test } from './bravo';

test('the page starts with a clean console, reads the host and the latest release, and saves no option', async ({ bravo }) => {
    const { page } = bravo;

    // The web UI starts before Playwright attaches, so the fixture does not record all the requests of that
    // start. The test reloads the page and observes a second start, against the same host.
    bravo.clear();
    await page.reload();
    await expect(page.locator('#ctrl-theme')).toBeVisible();

    // A fixed wait is the only way to assert that nothing else happens. 12 seconds is longer than
    // PBIDesktop.CheckSeconds, the 10 seconds of the timer that asks for the reports open in Power BI Desktop:
    // it asks only while the Connect dialog or the sheet of a report listens, so the welcome page must send no
    // GET /power-bi/desktop/reports. The telemetry policy test has the only other fixed wait.
    await page.waitForTimeout(12_000);

    expect(bravo.pageErrors).toEqual([]);
    expect(bravo.console.filter(entry => entry.type === 'error' || entry.type === 'warning')).toEqual([]);

    expect([...new Set(bravo.hostRequests())].sort()).toEqual(['GET /application', 'GET /events', 'GET /options', 'GET /policies', 'GET /releases/latest', 'GET /telemetry']);
    expect(bravo.requests.filter(request =>
        !request.url.startsWith('https://bravo.invalid/') && !request.url.startsWith(`${bravo.address}/`))).toEqual([]);

    // The viewport has the size that the fixture sets, and so has a screenshot: bytes 16 to 23 of a PNG file are
    // its width and height
    expect(await page.evaluate(() => [window.innerWidth, window.innerHeight])).toEqual([pageSize.width, pageSize.height]);
    const screenshot = await page.screenshot();
    expect([screenshot.readUInt32BE(16), screenshot.readUInt32BE(20)]).toEqual([pageSize.width, pageSize.height]);
});

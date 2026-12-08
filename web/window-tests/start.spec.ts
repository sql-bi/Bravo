import { createServer } from 'node:http';
import { closeServer, listenOnLoopback } from './loopback-server';
import { dataFolders, expect, pageSize, runApplication, runTimeout, test } from './bravo';

test('the page starts with a clean console, reads the host and the latest release, and saves no options', async ({ bravo }) => {
    const { page } = bravo;

    // The web UI starts before Playwright attaches, so the fixture doesn't record all the requests from that
    // startup. The test reloads the page and observes it start a second time, against the same host.
    bravo.clear();
    await page.reload();
    await expect(page.locator('#ctrl-theme')).toBeVisible();

    // A fixed wait is the only way to assert that nothing else happens. 12 seconds is longer than
    // PBIDesktop.CheckSeconds, the 10-second interval of the timer that requests the reports open in Power BI
    // Desktop. The timer sends requests only while something listens to it (PBIDesktop.poll), so the welcome page
    // must send no GET /power-bi/desktop/reports. The only other fixed wait is in the telemetry policy test.
    await page.waitForTimeout(12_000);

    expect(bravo.pageErrors).toEqual([]);
    expect(bravo.console.filter(entry => entry.type === 'error' || entry.type === 'warning')).toEqual([]);

    expect([...new Set(bravo.hostRequests())].sort()).toEqual(['GET /application', 'GET /events', 'GET /options', 'GET /policies', 'GET /releases/latest', 'GET /telemetry']);
    expect(bravo.requests.filter(request =>
        !request.url.startsWith('https://bravo.invalid/') && !request.url.startsWith(`${bravo.address}/`))).toEqual([]);

    // The viewport has the size that the fixture sets, and so does a screenshot. Bytes 16 to 23 of a PNG file
    // hold its width and height
    expect(await page.evaluate(() => [window.innerWidth, window.innerHeight])).toEqual([pageSize.width, pageSize.height]);
    const screenshot = await page.screenshot();
    expect([screenshot.readUInt32BE(16), screenshot.readUInt32BE(20)]).toEqual([pageSize.width, pageSize.height]);
});

test('the fixture keeps the page\'s console messages and requests, a screenshot, the trace, and the host log from a failed startup', async ({ webView }, testInfo) => {
    test.setTimeout(runTimeout);

    // The WebView2 control sends the web UI's requests to the host API through a proxy server on a port where
    // nothing listens. --proxy-bypass-list=<-loopback> removes the Chromium rule that sends no request to the
    // loopback address through a proxy server. The page itself comes from a local folder, through the WebView2
    // virtual host name mapping, so it loads, and its startup fails on the first requests to the host API.
    const port = await closedPort();
    const foldersBefore = await dataFolders();

    await expect(runApplication({
        webView,
        updateFeed: null,
        settingsFile: null,
        policies: null,
        proxyServer: null,
        telemetry: false,
        browserArguments: [`--proxy-server=http://127.0.0.1:${port}`, '--proxy-bypass-list=<-loopback>']
    }, testInfo, async () => {
        throw new Error('The page started.');
    })).rejects.toThrow('The page did not start. It shows the startup failure page with the message "Failed to fetch".');

    const names = testInfo.attachments.map(attachment => attachment.name);
    expect(names).toEqual(['page-start', 'screenshot', 'trace', expect.stringMatching(/^Logs\/Bravo-.+\.log$/)]);

    // These requests can fail before Playwright attaches to the page. The page-start file still contains them.
    const pageStart = String(testInfo.attachments[0].body);
    expect(pageStart).toContain('error console TypeError: Failed to fetch');
    for (const route of ['/application', '/options', '/policies', '/telemetry']) {
        expect(pageStart).toMatch(new RegExp(`error network http://127[.]0[.]0[.]1:[0-9]+${route} Failed to load resource: net::ERR_PROXY_CONNECTION_FAILED$`, 'm'));
        expect(pageStart).toMatch(new RegExp(` ms 0 http://127[.]0[.]0[.]1:[0-9]+${route}$`, 'm'));
    }

    expect(await dataFolders()).toEqual(foldersBefore);
});

/** Returns a port on the loopback address where nothing listens: the port of a server that has been closed. */
async function closedPort(): Promise<number> {
    const server = createServer();
    const port = await listenOnLoopback(server);
    await closeServer(server);
    return port;
}

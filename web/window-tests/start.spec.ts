import { realpathSync } from 'node:fs';
import { readdir } from 'node:fs/promises';
import { createServer } from 'node:http';
import os from 'node:os';
import { closeServer, listenOnLoopback } from './loopback-server';
import { dataFolderPrefix, expect, pageSize, runApplication, runTimeout, test } from './bravo';

test('the page starts with a clean console, reads the host and the latest release, and saves no option', async ({ bravo }) => {
    const { page } = bravo;

    // The web UI starts before Playwright attaches, so the fixture does not record all the requests of that
    // start. The test reloads the page and observes a second start, against the same host.
    bravo.clear();
    await page.reload();
    await expect(page.locator('#ctrl-theme')).toBeVisible();

    // A fixed wait is the only way to assert that nothing else happens. 12 seconds is longer than
    // PBIDesktop.CheckSeconds, the 10 seconds of the timer that asks for the reports open in Power BI Desktop:
    // it asks only while something listens to it (PBIDesktop.poll), so the welcome page must send no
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

test('a start that fails keeps the console messages and the requests of the page, a screenshot, the trace and the log of the host', async ({ webView }, testInfo) => {
    test.setTimeout(runTimeout);

    // The WebView2 control sends the requests of the web UI to the host API through a proxy server at a port where
    // nothing listens. --proxy-bypass-list=<-loopback> removes the rule of Chromium that sends no request to the
    // loopback address through a proxy server. The page itself comes from a local folder, through the virtual
    // host name mapping of WebView2, so it loads, and its start fails on the first requests to the host API.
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
    })).rejects.toThrow('The page did not start: it shows the start failure page, with the message "Failed to fetch".');

    const names = testInfo.attachments.map(attachment => attachment.name);
    expect(names).toEqual(['page-start', 'screenshot', 'trace', expect.stringMatching(/^Logs\/Bravo-.+\.log$/)]);

    // These requests can fail before Playwright attaches to the page. The page-start file has them all the same.
    const pageStart = String(testInfo.attachments[0].body);
    expect(pageStart).toContain('error console TypeError: Failed to fetch');
    for (const route of ['/application', '/options', '/policies', '/telemetry']) {
        expect(pageStart).toMatch(new RegExp(`error network http://127[.]0[.]0[.]1:[0-9]+${route} Failed to load resource: net::ERR_PROXY_CONNECTION_FAILED$`, 'm'));
        expect(pageStart).toMatch(new RegExp(` ms 0 http://127[.]0[.]0[.]1:[0-9]+${route}$`, 'm'));
    }

    expect(await dataFolders()).toEqual(foldersBefore);
});

/** Returns a port of the loopback address where nothing listens: the port of a server that was closed again. */
async function closedPort(): Promise<number> {
    const server = createServer();
    const port = await listenOnLoopback(server);
    await closeServer(server);
    return port;
}

/** Returns the names of the data folders of the fixture that exist in the temporary folder. */
async function dataFolders(): Promise<string[]> {
    return (await readdir(realpathSync.native(os.tmpdir()))).filter(name => name.startsWith(dataFolderPrefix)).sort();
}

import { expect, test } from './bravo';
import { chooseOption, closeOptions, openOptions } from './options';

// The arguments with which Power BI Desktop starts Bravo as an external tool: the server of the Analysis
// Services engine of the report, and the name of its database
const externalToolArguments = ['--server=localhost:12345', '--database=db'];

// The model of a report has no route in the host API yet, so the sheet of the report shows this error
const noModelYet = 'This feature is not available yet.';

test('a second start with a server is handed over, and the page logs it as an activation', async ({ bravo }) => {
    const { page } = bravo;

    // The web UI logs an Activation event that has a server name. The log is in the diagnostics pane, which
    // the Basic diagnostic level shows.
    await openOptions(bravo, 'telemetry');
    await chooseOption(bravo, 'diagnosticlevel', 'Basic');
    await closeOptions(bravo);
    const log = page.locator('#diagnostics .log .item .name');
    await expect(page.locator('#diagnostics')).toBeVisible();
    await expect(log.getByText('Activation', { exact: true })).toHaveCount(0);

    expect(await bravo.startAgain(externalToolArguments)).toBe(0);

    await expect(log.getByText('Activation', { exact: true })).toHaveCount(1);
});

test('a second start with the server of a report that Power BI Desktop has open opens that report under its name', async ({ bravo }) => {
    const { page } = bravo;
    await bravo.answerReportRequests([
        { id: 100, reportName: 'Budget', serverName: 'localhost:50000', connectionMode: 'Supported' },
        { id: 9188, reportName: 'Sales', serverName: 'localhost:12345', connectionMode: 'Supported' }
    ]);

    expect(await bravo.startAgain(externalToolArguments)).toBe(0);

    await expect(page.locator('.chrome-tab-title')).toHaveText(['Sales']);
    await expect(page.locator('.error-scene .message')).toHaveText(noModelYet);
});

// The host of this test lists the reports of the computer of the test, and no Power BI Desktop there has an
// engine on the port of the arguments
test('a second start with a server that no report has opens a report under the name of the server', async ({ bravo }) => {
    const { page } = bravo;
    bravo.clear();

    expect(await bravo.startAgain(externalToolArguments)).toBe(0);

    await expect(page.locator('.chrome-tab-title')).toHaveText(['localhost:12345']);
    await expect(page.locator('.error-scene .message')).toHaveText(noModelYet);
    expect(bravo.hostRequests().filter(request => request === 'GET /power-bi/desktop/reports')).toHaveLength(1);
});

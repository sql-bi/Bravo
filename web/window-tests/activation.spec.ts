import { expect, featureNotAvailable, test } from './bravo';
import { chooseOption, closeOptions, openOptions } from './options';

// The arguments with which Power BI Desktop starts Bravo as an external tool: the server of the Analysis
// Services engine of the report, and the name of its database
const externalToolArguments = ['--server=localhost:12345', '--database=db'];

// A list of reports in which 'Sales' has the engine of those arguments. Its database is not the one of the
// arguments: the list has the database that the engine holds now
const reportsWithTheEngineOfTheArguments = [
    { id: 100, reportName: 'Budget', serverName: 'localhost:50000', databaseName: '7d8e9f', connectionMode: 'Supported' },
    { id: 9188, reportName: 'Sales', serverName: 'localhost:12345', databaseName: '4d5e6f', connectionMode: 'Supported' }
];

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
    await bravo.answerReportRequests(reportsWithTheEngineOfTheArguments);

    expect(await bravo.startAgain(externalToolArguments)).toBe(0);

    // The model of a report has no route in the host API yet, so the sheet of the report shows that error
    await expect(page.locator('.chrome-tab-title')).toHaveText(['Sales']);
    await expect(page.locator('.error-scene .message')).toHaveText(featureNotAvailable);
});

// The page names the document of a report by the server and the database of the list, also when the second start
// names another database: the report that the second start opened and the same report of the list are one
// document, which the Connect dialog leaves out
test('a report that a second start opened is not offered again by the Connect dialog', async ({ bravo }) => {
    const { page } = bravo;
    await bravo.answerReportRequests(reportsWithTheEngineOfTheArguments);
    expect(await bravo.startAgain(externalToolArguments)).toBe(0);
    await expect(page.locator('.chrome-tab-title')).toHaveText(['Sales']);

    await page.locator('.chrome-tabs-add').click();

    await expect(page.locator('#dialog-connect .tabulator-row')).toHaveText(['Budget']);
});

// The host of this test lists the reports of the computer that runs the test, and no Power BI Desktop there has an
// engine on the port of the arguments
test('a second start with a server that no report has opens a report under the name of the server', async ({ bravo }) => {
    const { page } = bravo;
    bravo.clear();

    expect(await bravo.startAgain(externalToolArguments)).toBe(0);

    await expect(page.locator('.chrome-tab-title')).toHaveText(['localhost:12345']);
    await expect(page.locator('.error-scene .message')).toHaveText(featureNotAvailable);
    expect(bravo.reportRequests()).toHaveLength(1);
});

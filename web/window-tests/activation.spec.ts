import { expect, featureNotAvailable, test } from './bravo';
import { chooseOption, closeOptions, openOptions } from './options';

// The arguments that Power BI Desktop passes when it starts Bravo as an external tool: the server of the report's
// Analysis Services engine and the name of its database
const externalToolArguments = ['--server=localhost:12345', '--database=db'];

// A report list in which 'Sales' runs on the engine in those arguments. Its database isn't the one in the
// arguments, because the list has the database that the engine holds now
const reportsWithTheEngineOfTheArguments = [
    { id: 100, reportName: 'Budget', serverName: 'localhost:50000', databaseName: '7d8e9f', connectionMode: 'Supported' },
    { id: 9188, reportName: 'Sales', serverName: 'localhost:12345', databaseName: '4d5e6f', connectionMode: 'Supported' }
];

test('a second start with a server is handed over, and the page logs it as an activation', async ({ bravo }) => {
    const { page } = bravo;

    // The web UI logs an Activation event with a server name. The log is in the diagnostics pane, which
    // appears at the Basic diagnostic level.
    await openOptions(bravo, 'telemetry');
    await chooseOption(bravo, 'diagnosticlevel', 'Basic');
    await closeOptions(bravo);
    const log = page.locator('#diagnostics .log .item .name');
    await expect(page.locator('#diagnostics')).toBeVisible();
    await expect(log.getByText('Activation', { exact: true })).toHaveCount(0);

    expect(await bravo.startAgain(externalToolArguments)).toBe(0);

    await expect(log.getByText('Activation', { exact: true })).toHaveCount(1);
});

test('a second start with the server of a report open in Power BI Desktop opens that report under its name', async ({ bravo }) => {
    const { page } = bravo;
    await bravo.answerReportRequests(reportsWithTheEngineOfTheArguments);

    expect(await bravo.startAgain(externalToolArguments)).toBe(0);

    // The host API has no route for a report's model yet, so the report sheet shows that error
    await expect(page.locator('.chrome-tab-title')).toHaveText(['Sales']);
    await expect(page.locator('.error-scene .message')).toHaveText(featureNotAvailable);
});

// The page identifies a report document by the server and the database in the list, even when the second start
// specifies another database. So the report that the second start opened and the same report in the list are one
// document, which the Connect dialog leaves out
test('a report that a second start opened is not offered again by the Connect dialog', async ({ bravo }) => {
    const { page } = bravo;
    await bravo.answerReportRequests(reportsWithTheEngineOfTheArguments);
    expect(await bravo.startAgain(externalToolArguments)).toBe(0);
    await expect(page.locator('.chrome-tab-title')).toHaveText(['Sales']);

    await page.locator('.chrome-tabs-add').click();

    await expect(page.locator('#dialog-connect .tabulator-row')).toHaveText(['Budget']);
});

// The host in this test lists the reports on the computer that runs the test, and no Power BI Desktop there has an
// engine on the port in the arguments
test('a second start with a server that belongs to no report opens a report named after the server', async ({ bravo }) => {
    const { page } = bravo;
    bravo.clear();

    expect(await bravo.startAgain(externalToolArguments)).toBe(0);

    await expect(page.locator('.chrome-tab-title')).toHaveText(['localhost:12345']);
    await expect(page.locator('.error-scene .message')).toHaveText(featureNotAvailable);
    expect(bravo.reportRequests()).toHaveLength(1);
});

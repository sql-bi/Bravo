import { type Bravo, expect, featureNotAvailable, test } from './bravo';

const rows = '#dialog-connect .tabulator-row';
const browseLink = '#dialog-connect .browse-reports';
const waitingForTheFile = '#dialog-connect .observing';
const chosenFile = 'C:\\Reports\\Sales.pbix';

/** Opens the Connect dialog on the Power BI Desktop reports, chooses the report `name`, and confirms. */
async function openReport(bravo: Bravo, name: string) {
    const { page } = bravo;

    await page.locator('.quick-attach-pbi').click();
    await page.locator(rows).getByText(name).click();
    await page.locator('#dialog-connect .button[data-action=ok]').click();
}

/** Opens the Connect dialog on the Power BI Desktop reports, with none listed, and clicks Browse. */
async function browse(bravo: Bravo) {
    const { page } = bravo;

    await bravo.answerReportRequests([]);
    await page.locator('.quick-attach-pbi').click();
    await page.locator(browseLink).click();
}

test('the Connect dialog requests the Power BI Desktop reports once when it opens, and lists them by name', async ({ bravo }) => {
    const { page } = bravo;
    await bravo.answerReportRequests([
        { id: 300, reportName: 'Sales <i>2026</i>', serverName: 'localhost:51000', databaseName: '4d5e6f', connectionMode: 'Supported' },
        { id: 100, reportName: 'Budget', serverName: 'localhost:50000', databaseName: '7d8e9f', connectionMode: 'Supported' },
        { id: 200, connectionMode: 'UnsupportedProcessNotReady' }
    ]);
    bravo.clear();

    await page.locator('.quick-attach-pbi').click();

    // A report that isn't ready has no name yet and is left out. A name is shown as text, so its markup isn't
    // interpreted.
    await expect(page.locator(rows)).toHaveText(['Budget', 'Sales <i>2026</i>']);
    expect(bravo.reportRequests()).toHaveLength(1);
    expect(bravo.console.filter(entry => entry.type === 'error' || entry.type === 'warning')).toEqual([]);
});

test('a report chosen in the Connect dialog opens in a sheet under its name', async ({ bravo }) => {
    const { page } = bravo;
    await bravo.answerReportRequests([
        { id: 100, reportName: 'Budget', serverName: 'localhost:50000', databaseName: '7d8e9f', connectionMode: 'Supported' }
    ]);

    await openReport(bravo, 'Budget');

    // The host API has no route for a report's model yet
    await expect(page.locator('.chrome-tab-title')).toHaveText(['Budget']);
    await expect(page.locator('.error-scene .message')).toHaveText(featureNotAvailable);
});

// The engine of a report with a live connection holds no database, because the model is on another server
test('a report with a live connection opens with an explanation of why it has no model and what to do', async ({ bravo }) => {
    const { page } = bravo;
    await bravo.answerReportRequests([
        { id: 100, reportName: 'Live', connectionMode: 'UnsupportedDatabaseCollectionEmpty' }
    ]);

    await openReport(bravo, 'Live');

    await expect(page.locator('.chrome-tab-title')).toHaveText(['Live']);
    await expect(page.locator('.error-scene .message')).toContainText('does not contain any databases. Try to connect to the report using the Bravo icon');
});

// Such reports have no server or database in the list, so each one is a separate document, identified by its
// process ID
test('two reports with a live connection open in two sheets', async ({ bravo }) => {
    const { page } = bravo;
    await bravo.answerReportRequests([
        { id: 100, reportName: 'Live sales', connectionMode: 'UnsupportedDatabaseCollectionEmpty' },
        { id: 200, reportName: 'Live budget', connectionMode: 'UnsupportedDatabaseCollectionEmpty' }
    ]);
    await openReport(bravo, 'Live sales');
    await expect(page.locator('.chrome-tab-title')).toHaveText(['Live sales']);

    await page.locator('.chrome-tabs-add').click();
    await expect(page.locator(rows)).toHaveText(['Live budget']);
    await page.locator(rows).getByText('Live budget').click();
    await page.locator('#dialog-connect .button[data-action=ok]').click();

    await expect(page.locator('.chrome-tab-title')).toHaveText(['Live sales', 'Live budget']);
});

test('the Connect dialog shows why the Power BI Desktop reports couldn\'t be listed', async ({ bravo }) => {
    const { page } = bravo;
    await bravo.answerReportRequestsWithProblem('DesktopReportsListFailed');

    await page.locator('.quick-attach-pbi').click();

    await expect(page.locator('#dialog-connect .tabulator-placeholder')).toHaveText(
        'Windows did not tell which programs are running, so the reports open in Power BI Desktop cannot be listed. Bravo tries again every few seconds.');
    await expect(page.locator(rows)).toHaveCount(0);
    expect(bravo.pageErrors).toEqual([]);
});

// The host in this test lists the reports on the computer that runs the test. Whatever Power BI Desktop has open
// there, the dialog shows the list, or the text for an empty list, and the list request doesn't fail
test('the Connect dialog shows the reports that the host finds on this computer', async ({ bravo }) => {
    const { page } = bravo;
    bravo.clear();

    await page.locator('.quick-attach-pbi').click();

    await expect(page.locator(`${rows}, #dialog-connect .tabulator-placeholder`).first()).toBeVisible();
    expect(bravo.reportRequests()).toHaveLength(1);
    expect(bravo.pageErrors).toEqual([]);
    expect(bravo.console.filter(entry => entry.type === 'error' || entry.type === 'warning')).toEqual([]);
});

test('a file chosen with Browse opens in Power BI Desktop, and its report opens in a sheet under its name', async ({ bravo }) => {
    const { page } = bravo;
    await bravo.answerFileRequests(chosenFile);
    await bravo.answerOpenReportRequests({ id: 300, reportName: 'Sales', serverName: 'localhost:51000', databaseName: '4d5e6f', connectionMode: 'Supported' });

    await browse(bravo);

    await expect(page.locator('.chrome-tab-title')).toHaveText(['Sales']);
    expect(bravo.openedFiles).toEqual([chosenFile]);
    expect(bravo.pageErrors).toEqual([]);
});

test('Cancel stops waiting for a file\'s report, and the Connect dialog stays open', async ({ bravo }) => {
    const { page } = bravo;
    await bravo.answerFileRequests(chosenFile);
    await bravo.leaveOpenReportRequestsPending();

    await browse(bravo);
    await expect(page.locator(waitingForTheFile)).toContainText('Waiting for file opening in Power BI Desktop...');
    await page.locator(`${waitingForTheFile} .cancel-observing`).click();

    // The report request gets no response, so the wait ends only because the page aborted it
    await expect(page.locator(waitingForTheFile)).toHaveCount(0);
    await expect(page.locator(browseLink)).toBeVisible();
    await expect(page.locator('#dialog-error')).toHaveCount(0);
    expect(bravo.openedFiles).toEqual([chosenFile]);
});

test('a file that Power BI Desktop fails to open shows the reason, and the Connect dialog stays open', async ({ bravo }) => {
    const { page } = bravo;
    await bravo.answerFileRequests(chosenFile);
    await bravo.answerOpenReportRequestsWithProblem('DesktopReportOpenFailed');

    await browse(bravo);

    await expect(page.locator('#dialog-error .message')).toContainText(
        'Power BI Desktop did not open the file. Check that the file exists and that Power BI Desktop is installed.');
    await expect(page.locator(waitingForTheFile)).toHaveCount(0);
    await expect(page.locator(browseLink)).toBeVisible();
});

// Closing Power BI Desktop while it loads the file is how the user cancels opening it, so it isn't an error
test('closing Power BI Desktop while it loads the file leaves the Connect dialog as it was', async ({ bravo }) => {
    const { page } = bravo;
    await bravo.answerFileRequests(chosenFile);
    await bravo.answerOpenReportRequests(null);
    const answered = page.waitForResponse(response => new URL(response.url()).pathname === '/power-bi/desktop/reports/open');

    await browse(bravo);
    await answered;

    // The page shows the error, if any, before it removes the waiting message
    await expect(page.locator(waitingForTheFile)).toHaveCount(0);
    await expect(page.locator(browseLink)).toBeVisible();
    await expect(page.locator('#dialog-error')).toHaveCount(0);
    await expect(page.locator('.chrome-tab-title')).toHaveCount(0);
    expect(bravo.openedFiles).toEqual([chosenFile]);
});

test('closing the Windows dialog without choosing a file opens nothing', async ({ bravo }) => {
    const { page } = bravo;
    await bravo.answerFileRequests(null);
    await bravo.leaveOpenReportRequestsPending();
    bravo.clear();

    await browse(bravo);

    // Browse accepts another click only after the first one completes. A request to open the file would come
    // before the second request to choose a file
    await expect(async () => {
        await page.locator(browseLink).click();
        expect(bravo.hostRequests().filter(request => request === 'POST /files/choose').length).toBeGreaterThanOrEqual(2);
    }).toPass();
    expect(bravo.openedFiles).toEqual([]);
    await expect(page.locator(waitingForTheFile)).toHaveCount(0);
});

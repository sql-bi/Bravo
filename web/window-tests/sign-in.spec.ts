import { type Bravo, expect, featureNotAvailable, test } from './bravo';

const signInDialog = '#dialog-power-bi-signin';
const signInButton = `${signInDialog} .signin-do`;
const signInError = `${signInDialog} .signin-error`;
const modelNameCells = '#dialog-connect .tabulator-row .tabulator-cell[tabulator-field=name]';
const accountButton = '#ctrl-user';

const account = { id: 'account-id', userPrincipalName: 'ada@contoso.com', displayName: 'Ada Lovelace' };

const models = [
    { id: '8f3c1d2e-0000-4000-8000-000000000001', name: 'Sales <i>2026</i>', workspaceName: 'Finance', owner: 'Ada Lovelace', endorsement: 'Certified', connectionMode: 'Supported' },
    { id: '8f3c1d2e-0000-4000-8000-000000000002', name: 'Budget', endorsement: 'None', connectionMode: 'Supported' },
    { id: '8f3c1d2e-0000-4000-8000-000000000003', name: 'Azure', workspaceName: 'Finance', endorsement: 'None', connectionMode: 'UnsupportedAzureAnalysisServices' }
];

// The arguments that Power BI Desktop passes when it starts Bravo as an external tool from a report with a live
// connection to a Power BI semantic model. --database is the model ID, here the ID of 'Budget'
const liveConnectionArguments = ['--server=pbiazure://api.powerbi.com', '--database=8F3C1D2E-0000-4000-8000-000000000002'];

/** Opens the Connect dialog on the tab that lists the Power BI semantic models. */
async function openSemanticModelsTab(bravo: Bravo) {
    await bravo.page.locator('.quick-connect-pbi').click();
}

/** Types the email address in the sign-in dialog, waits for the environments, and clicks Sign In. */
async function submitSignInDialog(bravo: Bravo) {
    const { page } = bravo;

    // The dialog looks up the environments on keyup, so type the address instead of setting it
    await page.locator(`${signInDialog} .signin-email`).pressSequentially(account.userPrincipalName);
    await page.locator(`${signInButton}:not([disabled])`).click();
}

/** Signs in from the Connect dialog and waits for the semantic models. */
async function signInFromConnectDialog(bravo: Bravo) {
    const { page } = bravo;

    await openSemanticModelsTab(bravo);
    await page.locator('#dialog-connect .quick-signin .signin').click();
    await submitSignInDialog(bravo);
    await expect(page.locator(modelNameCells)).toHaveCount(models.length);
}

test('the Connect dialog prompts a signed-out user to sign in, then lists the semantic models by name', async ({ bravo }) => {
    const { page } = bravo;
    await bravo.mockSignIn(account);
    await bravo.mockSemanticModels(models);

    await openSemanticModelsTab(bravo);
    await expect(page.locator('#dialog-connect .quick-signin p')).toHaveText('You are not connected to Power BI - please sign in to proceed.');
    await page.locator('#dialog-connect .quick-signin .signin').click();
    await submitSignInDialog(bravo);

    // A name is rendered as text, not as markup
    await expect(page.locator(modelNameCells)).toHaveText(['Azure', 'Budget', 'Sales <i>2026</i>']);
    await expect(page.locator(signInDialog)).toHaveCount(0);
    await expect(page.locator(accountButton)).toHaveAttribute('title', 'Signed in as Ada Lovelace');
    expect(bravo.signInRequests).toEqual([{ email: 'ada@contoso.com', environmentName: 'GlobalCloud' }]);
    expect(bravo.console.filter(entry => entry.type === 'error' || entry.type === 'warning')).toEqual([]);
});

test('a failed sign-in shows the error in the dialog and leaves it open for a retry', async ({ bravo }) => {
    const { page } = bravo;
    await bravo.mockSignInFailure('SignInTimedOut');

    await page.locator(accountButton).click();
    await submitSignInDialog(bravo);

    await expect(page.locator(signInError)).toContainText('The sign-in timed out. Try again.');
    await expect(page.locator(`${signInButton}:not([disabled])`)).toBeVisible();
    await expect(page.locator(accountButton)).toHaveAttribute('title', 'Sign In');
});

test('closing the sign-in window leaves the dialog open without an error', async ({ bravo }) => {
    const { page } = bravo;
    await bravo.mockSignIn(null);

    await page.locator(accountButton).click();
    await submitSignInDialog(bravo);

    await expect(page.locator(`${signInButton}:not([disabled])`)).toBeVisible();
    await expect(page.locator(signInError)).toHaveText('');
    expect(bravo.signInRequests).toHaveLength(1);
});

test('the web UI silently signs in the last account at startup', async ({ bravo }) => {
    const { page } = bravo;
    await bravo.mockSignIn(account);
    await bravo.mockSemanticModels(models);
    await signInFromConnectDialog(bravo);
    bravo.clear();

    await page.reload();

    await expect(page.locator(accountButton)).toHaveAttribute('title', 'Signed in as Ada Lovelace');
    expect(bravo.signInRequests).toEqual([{ email: 'ada@contoso.com', environmentName: 'GlobalCloud' }]);
    expect(bravo.hostRequests()).toContain('POST /power-bi/service/account/sign-in-silently');
    expect(bravo.hostRequests()).not.toContain('POST /power-bi/service/account/sign-in');
});

test('signing out forgets the account, so the next startup does not sign in', async ({ bravo }) => {
    const { page } = bravo;
    await bravo.mockSignIn(account);
    await bravo.mockSemanticModels(models);
    await signInFromConnectDialog(bravo);
    await page.locator('#dialog-connect .ctrl-close').click();

    await page.locator(accountButton).click();
    await page.getByText('Sign Out', { exact: true }).click();
    await expect(page.locator(accountButton)).toHaveAttribute('title', 'Sign In');
    bravo.clear();
    await page.reload();
    await expect(page.locator('#ctrl-theme')).toBeVisible();

    await expect(page.locator(accountButton)).toHaveAttribute('title', 'Sign In');
    expect(bravo.signInRequests).toEqual([]);
});

test('a semantic model selected in the Connect dialog opens in a sheet under its name', async ({ bravo }) => {
    const { page } = bravo;
    await bravo.mockSignIn(account);
    await bravo.mockSemanticModels(models);
    await signInFromConnectDialog(bravo);

    await page.locator(modelNameCells).getByText('Budget').click();
    await page.locator('#dialog-connect .button[data-action=ok]').click();

    // The host API has no route for reading a semantic model yet
    await expect(page.locator('.chrome-tab-title')).toHaveText(['Budget']);
    await expect(page.locator('.error-scene .message')).toHaveText(featureNotAvailable);
});

test('a semantic model with a live connection to Azure Analysis Services opens with an error that explains why it is not supported', async ({ bravo }) => {
    const { page } = bravo;
    await bravo.mockSignIn(account);
    await bravo.mockSemanticModels(models);
    await signInFromConnectDialog(bravo);

    await page.locator(modelNameCells).getByText('Azure').click();
    await page.locator('#dialog-connect .button[data-action=ok]').click();

    await expect(page.locator('.chrome-tab-title')).toHaveText(['Azure']);
    await expect(page.locator('.error-scene .message')).toContainText("Bravo doesn't support datasets with a live connection to Azure Analysis Services.");
});

test('a failed request for the semantic models shows the error in the Connect dialog', async ({ bravo }) => {
    const { page } = bravo;
    await bravo.mockSignIn(account);
    await bravo.mockSemanticModelsFailure('ServiceRequestFailed');

    await openSemanticModelsTab(bravo);
    await page.locator('#dialog-connect .quick-signin .signin').click();
    await submitSignInDialog(bravo);

    await expect(page.locator('#dialog-connect .notice p').first()).toContainText('The Power BI service returned an unexpected response. Try again later.');
});

test('a second start with a Power BI service server opens the semantic model whose ID is in --database', async ({ bravo }) => {
    const { page } = bravo;
    await bravo.mockSemanticModels(models);

    expect(await bravo.startAgain(liveConnectionArguments)).toBe(0);

    // The host API has no route for reading a semantic model yet, so the sheet shows that error
    await expect(page.locator('.chrome-tab-title')).toHaveText(['Budget']);
    await expect(page.locator('.error-scene .message')).toHaveText(featureNotAvailable);
});

// This test mocks no route, because the real host has no signed-in account and calls no external service
test('a second start with a Power BI service server prompts a signed-out user to sign in, and opens nothing if the user closes the dialog', async ({ bravo }) => {
    const { page } = bravo;

    expect(await bravo.startAgain(liveConnectionArguments)).toBe(0);
    await expect(page.locator(signInDialog)).toBeVisible();
    await page.locator(`${signInDialog} .ctrl-close`).click();

    await expect(page.locator(signInDialog)).toHaveCount(0);
    await expect(page.locator('.chrome-tab-title')).toHaveCount(0);
    expect(bravo.hostRequests()).toContain('GET /power-bi/service/semantic-models');
});

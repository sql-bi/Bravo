import { expect, test } from './bravo';
import { chooseOption, closeOptions, openOptions } from './options';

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

    // The arguments with which Power BI Desktop starts Bravo as an external tool
    expect(await bravo.startAgain(['--server=localhost:12345', '--database=db'])).toBe(0);

    await expect(log.getByText('Activation', { exact: true })).toHaveCount(1);
});

import { createHash } from 'node:crypto';
import { type Bravo, expect, test } from './bravo';
import { chooseOption, openOptions, optionsSaved, showSection } from './options';
import type { TelemetryItem } from './test-ingestion';

// Tests for the web UI telemetry, which the application sends to the test ingestion endpoint
// (test-ingestion.ts). The web UI gets its telemetry configuration from the host (GET /telemetry): the
// connection string, the user ID, the session ID and the custom properties. It sends telemetry only with the
// user's consent, unless the TelemetryEnabled policy decides instead.

// The web UI's Application Insights SDK buffers the items and sends them in one batch, at most 15 seconds after
// the first one, which is the default value of its maxBatchInterval setting
const sendSeconds = 15;

function namesOf(items: TelemetryItem[]) {
    return items.map(item => item.data.baseData.name);
}

function themesOf(items: TelemetryItem[]) {
    return items.filter(item => item.data.baseData.name === 'Theme').map(item => item.data.baseData.properties?.theme);
}

/** Clicks the telemetry toggle in the options dialog and expects the PUT /options response to have the value `on`. */
async function turnTelemetry(bravo: Bravo, on: boolean) {
    await showSection(bravo, 'telemetry');
    const control = bravo.page.locator('#dialog-options #body-telemetry #telemetryenabled');
    const saved = optionsSaved(bravo);
    await control.locator('.slider').click();

    expect(await (await saved).json()).toMatchObject({ telemetryEnabled: on });
}

test.describe('telemetry on', () => {

    test.use({ telemetry: true });

    test('the page reports its startup and its first page with the host\'s user and session', async ({ bravo }) => {
        const { items } = bravo.ingestion;

        await expect.poll(() => namesOf(items), { timeout: 2 * sendSeconds * 1000 }).toEqual(expect.arrayContaining(['Start', 'Welcome']));

        // The 1.0.x user ID: the SHA-256 hash of `<computer name>\<user name>`, which reveals neither name
        const userId = createHash('sha256').update(`${process.env.COMPUTERNAME}\\${process.env.USERNAME}`, 'utf8').digest('hex');
        const start = items.find(item => item.data.baseData.name === 'Start');
        expect(start.tags['ai.user.id']).toBe(userId);
        expect(start.tags['ai.session.id']).toMatch(/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/);
        expect(start.data.baseData.properties).toMatchObject({ ProductName: 'Bravo', PublishMode: 'None' });
        expect(items.map(item => item.data.baseType)).not.toContain('PageviewPerformanceData');
    });

    test('turned off, the page sends nothing more; turned back on, it sends again from then on', async ({ bravo }) => {
        const { items } = bravo.ingestion;
        await openOptions(bravo, 'telemetry');

        await turnTelemetry(bravo, false);
        await showSection(bravo, 'general');
        expect((await chooseOption(bravo, 'theme', 'Dark')).status()).toBe(200);

        await turnTelemetry(bravo, true);
        await showSection(bravo, 'general');
        expect((await chooseOption(bravo, 'theme', 'Light')).status()).toBe(200);

        // If the web UI had tracked the Dark theme while telemetry was off, the SDK would send it in the same
        // batch as Light or in an earlier one, so by the time Light arrives, Dark would have arrived too
        await expect.poll(() => themesOf(items), { timeout: 2 * sendSeconds * 1000 }).toContain('Light');
        expect(themesOf(items)).toEqual(['Light']);
    });
});

test.describe('a policy that turns telemetry off', () => {

    test.use({ telemetry: true, settingsFile: JSON.stringify({ telemetryEnabled: true }), policies: { TelemetryEnabled: 0 } });

    test('stops the page from sending anything, regardless of the user\'s choice', async ({ bravo }) => {
        await openOptions(bravo, 'general');
        expect((await chooseOption(bravo, 'theme', 'Dark')).status()).toBe(200);

        // No event signals that an item will never arrive, so the test needs a fixed wait, 5 seconds longer
        // than the time the SDK buffers an item before it sends it
        await bravo.page.waitForTimeout((sendSeconds + 5) * 1000);

        expect(bravo.ingestion.items).toEqual([]);
        expect(bravo.requests.filter(request => request.url.startsWith(bravo.ingestion.origin))).toEqual([]);
    });
});

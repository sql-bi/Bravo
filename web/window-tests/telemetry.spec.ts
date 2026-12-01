import { createHash } from 'node:crypto';
import { type Bravo, expect, test } from './bravo';
import { chooseOption, openOptions, showSection } from './options';
import type { TelemetryItem } from './test-ingestion';

// Tests of the web UI telemetry, which the application sends to the ingestion endpoint of the test
// (test-ingestion.ts). The web UI gets its telemetry configuration from the host (GET /telemetry): the
// connection string, the user ID, the session ID and the custom properties. It sends telemetry only with the
// consent of the user, unless the TelemetryEnabled policy decides.

// The Application Insights SDK of the web UI buffers the items and sends them in one batch, at most 15 seconds
// after the first one: the default of its maxBatchInterval setting
const sendSeconds = 15;

function namesOf(items: TelemetryItem[]) {
    return items.map(item => item.data.baseData.name);
}

function themesOf(items: TelemetryItem[]) {
    return items.filter(item => item.data.baseData.name === 'Theme').map(item => item.data.baseData.properties?.theme);
}

/** Clicks the telemetry toggle in the options dialog, and expects the PUT /options response to hold the value `on`. */
async function turnTelemetry(bravo: Bravo, on: boolean) {
    await showSection(bravo, 'telemetry');
    const control = bravo.page.locator('#dialog-options #body-telemetry #telemetryenabled');
    const saved = bravo.page.waitForResponse(response =>
        response.url() === `${bravo.address}/options` && response.request().method() === 'PUT');
    await control.locator('.slider').click();

    expect(await (await saved).json()).toMatchObject({ telemetryEnabled: on });
}

test.describe('telemetry on', () => {

    test.use({ telemetry: true });

    test('the page sends its start and its first page, as the user of the host, in the run of the host', async ({ bravo }) => {
        const { items } = bravo.ingestion;

        await expect.poll(() => namesOf(items), { timeout: 2 * sendSeconds * 1000 }).toEqual(expect.arrayContaining(['Start', 'Welcome']));

        // The user ID of 1.0.x: the SHA-256 hash of `<computer name>\<user name>`, which reveals neither name
        const userId = createHash('sha256').update(`${process.env.COMPUTERNAME}\\${process.env.USERNAME}`, 'utf8').digest('hex');
        const start = items.find(item => item.data.baseData.name === 'Start');
        expect(start.tags['ai.user.id']).toBe(userId);
        expect(start.tags['ai.session.id']).toMatch(/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/);
        expect(start.data.baseData.properties).toMatchObject({ ProductName: 'Bravo', PublishMode: 'None' });
        expect(items.map(item => item.data.baseType)).not.toContain('PageviewPerformanceData');
    });

    test('turned off, the page sends nothing more; turned on again, it sends from then', async ({ bravo }) => {
        const { items } = bravo.ingestion;
        await openOptions(bravo, 'telemetry');

        await turnTelemetry(bravo, false);
        await showSection(bravo, 'general');
        expect((await chooseOption(bravo, 'theme', 'Dark')).status()).toBe(200);

        await turnTelemetry(bravo, true);
        await showSection(bravo, 'general');
        expect((await chooseOption(bravo, 'theme', 'Light')).status()).toBe(200);

        // If the web UI had tracked the Dark theme while telemetry was off, the SDK would send it in the same
        // batch as Light or in an earlier one: when Light arrives, Dark would have arrived too
        await expect.poll(() => themesOf(items), { timeout: 2 * sendSeconds * 1000 }).toContain('Light');
        expect(themesOf(items)).toEqual(['Light']);
    });
});

test.describe('a policy that turns telemetry off', () => {

    test.use({ telemetry: true, settingsFile: JSON.stringify({ telemetryEnabled: true }), policies: { TelemetryEnabled: 0 } });

    test('stops the page from sending anything, whatever the user chose', async ({ bravo }) => {
        await openOptions(bravo, 'general');
        expect((await chooseOption(bravo, 'theme', 'Dark')).status()).toBe(200);

        // No event signals that an item will never arrive, so the test needs a fixed wait: 5 seconds longer
        // than the SDK buffers an item before it sends it
        await bravo.page.waitForTimeout((sendSeconds + 5) * 1000);

        expect(bravo.ingestion.items).toEqual([]);
        expect(bravo.requests.filter(request => request.url.startsWith(bravo.ingestion.origin))).toEqual([]);
    });
});

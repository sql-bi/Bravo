import type { Response } from '@playwright/test';
import type { Bravo } from './bravo';

// Helpers that drive the options dialog as a user does, starting from its button in the sidebar.

export type OptionsSection = 'general' | 'proxy' | 'telemetry' | 'dev' | 'about';

export async function openOptions(bravo: Bravo, section: OptionsSection) {
    await bravo.page.locator('#ctrl-options').click();
    await showSection(bravo, section);
}

export async function showSection(bravo: Bravo, section: OptionsSection) {
    await bravo.page.locator(`#dialog-options #item-${section}`).click();
}

/** Selects a value in the drop-down list of an option, and returns the response to the PUT /options request that saves it. */
export async function chooseOption(bravo: Bravo, option: string, value: string): Promise<Response> {
    const saved = bravo.page.waitForResponse(response =>
        response.url() === `${bravo.address}/options` && response.request().method() === 'PUT');
    await bravo.page.locator(`#dialog-options #${option} select.listener`).selectOption(value);
    return await saved;
}

export async function closeOptions(bravo: Bravo) {
    await bravo.page.locator('#dialog-options footer .button[data-action="ok"]').click();
    await bravo.page.locator('#dialog-options').waitFor({ state: 'detached' });
}

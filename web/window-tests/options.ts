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

/** Returns a promise of the response to the next PUT /options request. Call it before the action that saves. */
export function optionsSaved(bravo: Bravo): Promise<Response> {
    return bravo.page.waitForResponse(response =>
        response.url() === `${bravo.address}/options` && response.request().method() === 'PUT');
}

/** Selects a value in an option's drop-down list and returns the response to the PUT /options request that saves it. */
export async function chooseOption(bravo: Bravo, option: string, value: string): Promise<Response> {
    const saved = optionsSaved(bravo);
    await bravo.page.locator(`#dialog-options #${option} select.listener`).selectOption(value);
    return await saved;
}

export async function closeOptions(bravo: Bravo) {
    await bravo.page.locator('#dialog-options footer .button[data-action="ok"]').click();
    await bravo.page.locator('#dialog-options').waitFor({ state: 'detached' });
}

/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { vi } from 'vitest';

/**
 * Creates the mock of main.ts for a unit test. Importing the real main.ts starts the whole web UI, and the
 * other modules import the controllers from it (optionsController, logger, telemetry and so on). The mock
 * exports stubs that do nothing. A test passes in `parts` the exports that it needs to control.
 *
 *     vi.mock("../../main", async () => (await import("../main-mock")).createMainMock());
 */
export function createMainMock(parts: Record<string, unknown> = {}) {
    return {
        application: { version: "1.2.3", isDevelopmentBuild: true, culture: { ietfLanguageTag: "en-US", twoLetterISOLanguageName: "en" } },
        optionsController: {
            options: { theme: "Auto", diagnosticLevel: "None", customOptions: { locale: "en", sidebarCollapsed: false } },
            on: vi.fn(),
            getOption: vi.fn(),
            update: vi.fn()
        },
        app: { currentVersion: { toString: () => "1.2.3" } },
        debug: { enabled: false, catchApiCall: (): null => null, logTelemetry: vi.fn() },
        logger: { log: vi.fn(), updateLog: vi.fn(), logError: vi.fn() },
        telemetry: { enabled: false, track: vi.fn(), trackError: vi.fn() },
        auth: { signedIn: false, account: <unknown>null, startupSignIn: Promise.resolve(), on: vi.fn(), signIn: vi.fn(), markSignedOut: vi.fn() },
        host: {},
        themeController: { on: vi.fn() },
        pbiDesktop: {},
        notificationCenter: { add: vi.fn() },
        hostEvents: {},
        ...parts
    };
}

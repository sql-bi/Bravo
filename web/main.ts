/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/
import { App, AppVersion } from './controllers/app';
import { Auth } from './controllers/auth';
import { Host } from './controllers/host';
import { connectHost } from './controllers/host-fetch';
import { HostEvents } from './controllers/host-events';
import { Options, OptionsController } from './controllers/options';
import { ThemeController } from './controllers/theme';
import { Telemetry } from './controllers/telemetry';
import { PBIDesktop } from './controllers/pbi-desktop';
import { NotifyCenter } from './controllers/notifications';
import { Logger } from './controllers/logger';
import { Debug } from './controllers/debug';
import { showStartFailure } from './view/start-failure';
import { ApplicationDetails, DiagnosticLevel, getApplication, getOptions, getPolicies, getTelemetry } from './generated/bravo';

// Load Tabulator modules
import { Tabulator, ColumnCalcsModule, DataTreeModule, FilterModule, FormatModule, InteractionModule, ResizeColumnsModule, ResizeTableModule, SelectRowModule, SortModule, TooltipModule  } from 'tabulator-tables';

Tabulator.registerModule([ColumnCalcsModule, DataTreeModule, FilterModule, FormatModule, InteractionModule, ResizeColumnsModule, ResizeTableModule, SelectRowModule, SortModule, TooltipModule]);

// Until the user options arrive from the API, the page follows `prefers-color-scheme`. In the main window the
// host has already set it to the theme of the user, with the preferred color scheme of the WebView2 profile; in
// a browser it is the color scheme of the system. The page therefore does not flash in the other theme while it
// waits for the options.
if (window.matchMedia && window.matchMedia("(prefers-color-scheme: dark)").matches)
    document.body.classList.add("dark");

// The objects that the other modules import from this module. start() assigns them in this order, so each one
// exists before the objects that are created after it.
let application: ApplicationDetails;
let debug: Debug;
let host: Host;
let optionsController: OptionsController;
let themeController: ThemeController;
let logger: Logger;
let telemetry: Telemetry;
let auth: Auth;
let pbiDesktop: PBIDesktop;
let notificationCenter: NotifyCenter;
let hostEvents: HostEvents;
let app: App;

/**
 * Starts the app. The page has no code path of its own for the main window or for a browser: in both,
 * `window.bravoHost` holds the base URL and the token of the host API before this script runs (see
 * `@types/global.d.ts`). Everything else that the app needs before it creates its controllers comes from the
 * API.
 */
async function start() {

    const connection = window.bravoHost;
    if (!connection)
        throw new Error("The page was not given the address and the token of the host (window.bravoHost).");

    connectHost(connection);
    const [applicationDetails, userOptions, policies, telemetryDetails] = await Promise.all([getApplication(), getOptions(), getPolicies(), getTelemetry()]);

    application = applicationDetails;
    debug = new Debug(application.isDevelopmentBuild);
    host = new Host(connection.address, connection.token);

    optionsController = new OptionsController(<Options>userOptions, policies);
    themeController = new ThemeController();
    logger = new Logger(optionsController.options.diagnosticLevel !== DiagnosticLevel.None);
    telemetry = new Telemetry(telemetryDetails);
    auth = new Auth();
    pbiDesktop = new PBIDesktop();
    notificationCenter = new NotifyCenter();
    hostEvents = new HostEvents(connection.address);

    app = new App(new AppVersion({
        version: application.version
    }));

    hostEvents.start();
}

start().catch(error => {
    // The app was not created, or only in part: the page shows the start failure in place of the app
    console.error(error);
    showStartFailure(document.querySelector(".root"), error);
});

export { application, debug, host, optionsController, themeController, auth, telemetry, pbiDesktop, notificationCenter, logger, hostEvents, app };

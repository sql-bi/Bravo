/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/
import { App, AppVersion } from './controllers/app';
import { Auth } from './controllers/auth';
import { ApplicationInfo, Host } from './controllers/host';
import { DiagnosticLevelType, OptionsController } from './controllers/options';
import { ThemeController } from './controllers/theme';
import { Telemetry } from './controllers/telemetry';
import { PBIDesktop } from './controllers/pbi-desktop';
import { NotifyCenter } from './controllers/notifications';
import { Logger } from './controllers/logger';
import { Debug } from './controllers/debug';
import { _ } from './helpers/utils';
import { AppError } from './model/exceptions';
import { ErrorScene } from './view/scene-error';

// Load Tabulator modules
import { Tabulator, ColumnCalcsModule, DataTreeModule, FilterModule, FormatModule, InteractionModule, ResizeColumnsModule, ResizeTableModule, SelectRowModule, SortModule, TooltipModule  } from 'tabulator-tables';

Tabulator.registerModule([ColumnCalcsModule, DataTreeModule, FilterModule, FormatModule, InteractionModule, ResizeColumnsModule, ResizeTableModule, SelectRowModule, SortModule, TooltipModule]);

let debug: Debug;
let host: Host;
let applicationInfo: ApplicationInfo;
let optionsController: OptionsController;
let themeController: ThemeController;
let logger: Logger;
let telemetry: Telemetry;
let auth: Auth;
let pbiDesktop: PBIDesktop;
let notificationCenter: NotifyCenter;
let app: App;

// Whoever opens the page puts the API key in the fragment of its address, which a browser never sends to a server.
// Keep the key for this tab, so that the page still has it after a reload, and take it out of the address.
function takeApiKey() {
    const apiKey = new URLSearchParams(location.hash.slice(1)).get("key");
    if (apiKey) {
        sessionStorage.setItem("bravo-api-key", apiKey);
        history.replaceState(null, "", "/");
    }

    return sessionStorage.getItem("bravo-api-key");
}

async function start() {
    debug = new Debug(process.env.NODE_ENV === "development");
    host = new Host(location.origin, takeApiKey());
    applicationInfo = await host.getApplication();

    // Build the controllers below without awaiting anything in between: they use each other as soon as a response
    // or an event arrives.
    optionsController = new OptionsController();
    themeController = new ThemeController();
    logger = new Logger(optionsController.options.diagnosticLevel !== DiagnosticLevelType.None);
    telemetry = new Telemetry();
    auth = new Auth();
    pbiDesktop = new PBIDesktop();
    notificationCenter = new NotifyCenter();

    app = new App(new AppVersion({
        version: applicationInfo.version
    }));
}

start().catch(error => {
    // Nothing else is on the page yet, so the error takes its place.
    new ErrorScene("startup-error", _(".root"), error instanceof AppError ? error : AppError.InitFromError(error));
});

export { debug, host, applicationInfo, optionsController, themeController, auth, telemetry, pbiDesktop, notificationCenter, logger, app };

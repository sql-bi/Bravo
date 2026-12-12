/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/
import { App, AppVersion } from './controllers/app';
import { Auth } from './controllers/auth';
import { ApplicationInfo, Host } from './controllers/host';
import { getApiToken } from './controllers/api-token';
import { DiagnosticLevelType, OptionsController } from './controllers/options';
import { ThemeController } from './controllers/theme';
import { Telemetry } from './controllers/telemetry';
import { PBIDesktop } from './controllers/pbi-desktop';
import { NotifyCenter } from './controllers/notifications';
import { Logger } from './controllers/logger';
import { Debug } from './controllers/debug';

// Load Tabulator modules
import { Tabulator, ColumnCalcsModule, DataTreeModule, FilterModule, FormatModule, InteractionModule, ResizeColumnsModule, ResizeTableModule, SelectRowModule, SortModule, TooltipModule  } from 'tabulator-tables';

Tabulator.registerModule([ColumnCalcsModule, DataTreeModule, FilterModule, FormatModule, InteractionModule, ResizeColumnsModule, ResizeTableModule, SelectRowModule, SortModule, TooltipModule]);

// Init the app
let applicationInfo: ApplicationInfo;
let debug: Debug;
let host: Host;
let optionsController: OptionsController;
let themeController: ThemeController;
let logger: Logger;
let telemetry: Telemetry;
let auth: Auth;
let pbiDesktop: PBIDesktop;
let notificationCenter: NotifyCenter;
let app: App;

start();

async function start() {

    const token = await getApiToken();
    if (token) {
        host = new Host(token);
        applicationInfo = await host.getApplication().catch(() => null);
    }

    if (!applicationInfo) {
        // Opening the address that Bravo printed changes only the fragment, which doesn't reload the page.
        window.addEventListener("hashchange", () => location.reload());
        document.querySelector(".root").textContent = "This address has no valid API token. Open the address that Bravo printed when it started.";
        return;
    }

    debug = new Debug(applicationInfo.debug);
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

export { applicationInfo, debug, host, optionsController, themeController, auth, telemetry, pbiDesktop, notificationCenter, logger, app };
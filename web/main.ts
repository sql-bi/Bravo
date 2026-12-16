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

async function start() {
    debug = new Debug(process.env.NODE_ENV === "development");
    host = new Host(location.origin);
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

start();

export { debug, host, applicationInfo, optionsController, themeController, auth, telemetry, pbiDesktop, notificationCenter, logger, app };

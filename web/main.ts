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
import { I18n } from './model/i18n';
import { ErrorAlert } from './view/error-alert';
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

// The fragment of the page's address holds the API key and the theme. Browsers never send it to a server. Store both for
// this tab, so that they survive a reload, and remove them from the address.
function takeFragment() {
    const parameters = new URLSearchParams(location.hash.slice(1));
    if (parameters.has("key")) {
        sessionStorage.setItem("bravo-api-key", parameters.get("key"));
        sessionStorage.setItem("bravo-theme", parameters.get("theme"));
        history.replaceState(null, "", "/");
    }
}

async function start() {
    takeFragment();
    // Do this before the first request, because the browser draws the page while it waits for the response.
    ThemeController.ApplyStoredTheme();

    debug = new Debug(process.env.NODE_ENV === "development");
    host = new Host(location.origin, sessionStorage.getItem("bravo-api-key"));
    const [application, settingsResponse] = await Promise.all([host.getApplication(), host.getSettings()]);
    applicationInfo = application;

    // Build the controllers below without awaiting anything in between: they use each other as soon as a response
    // or an event arrives.
    optionsController = new OptionsController(settingsResponse);
    // Until now, the page has used the browser's language, for example for a startup error.
    I18n.instance.language = optionsController.options.customOptions.locale;
    themeController = new ThemeController();
    logger = new Logger(optionsController.options.diagnosticLevel !== DiagnosticLevelType.None);
    telemetry = new Telemetry();
    auth = new Auth();
    pbiDesktop = new PBIDesktop();
    notificationCenter = new NotifyCenter();

    app = new App(new AppVersion({
        version: applicationInfo.version
    }));

    // Wait until the user closes this dialog, because opening the startup report can also display an error.
    if (settingsResponse.problem)
        await new ErrorAlert(AppError.InitFromProblem(settingsResponse.problem)).show();

    app.openStartupReport();
}

start().catch(error => {
    // Nothing else is on the page yet, so the error takes its place.
    new ErrorScene("startup-error", _(".root"), error instanceof AppError ? error : AppError.InitFromError(error));
});

export { debug, host, applicationInfo, optionsController, themeController, auth, telemetry, pbiDesktop, notificationCenter, logger, app };

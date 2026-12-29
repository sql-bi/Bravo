/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { Dic, Utils } from '../helpers/utils';
import { auth, debug, logger } from '../main';
import { DocType } from '../model/doc';
import { AppError, AppErrorType, AppProblem } from '../model/exceptions';
import { PBICloudDataset, PBICloudDatasetConnectionMode } from '../model/pbi-dataset';
import { DaxError, TabularDatabase, TabularMeasure } from '../model/tabular';
import { Account, SignInRequest } from './auth';
import { DiagnosticLevelType, Options, Policies } from './options';
import { PBIDesktopReport } from '../model/pbi-report';
import { ThemeType } from './theme';
import { i18n } from '../model/i18n';
import { strings } from '../model/strings';
import { LogMessageObj } from './logger';
import { DateConfiguration, DateOptions, DateTemplate, sanitizeTemplates, TableNameStatus } from '../model/dates';
import { ModelChanges, SampleRow } from '../model/model-changes';
import { CloudEnvironment } from '../model/pbi-cloud';
import { PowerBISignin } from '../view/powerbi-signin';
import { DialogResponse } from '../view/dialog';

interface ApiRequest {
    action: string
    controller: AbortController
    timeout?: number
    aborted?: Utils.RequestAbortReason
}

export interface ProblemDetails {
    type?: string
    title?:	string
    status?: number
    detail?: string
    traceId?: string
    exception?: ExceptionDetails
}

// The unhandled exception behind a 500 response.
export interface ExceptionDetails {
    type: string
    message: string
    stackTrace: string
}

export interface HostSignInRequest {
    email: string
    environment: CloudEnvironment
}
export interface HostGetEnvironmentsResponse {
    environments: CloudEnvironment[]
}
export interface HostSignInResponse {
    account: Account
}
export interface FormatOptions {
    useShortLines: boolean
    skipSpaceAfterFunctions: boolean
    listSeparator: string
    decimalSeparator: string
}

export interface FormattedExpression {
    expression: string
    errors: DaxError[]
}

export type LineBreakStyle = "sameLine" | "newLine" | "auto";

// The host refuses the update if the expression in the report is no longer this one.
export interface MeasureUpdate {
    tableName: string
    name: string
    expression: string
    formattedExpression: string
}

export interface BrokenMeasure {
    tableName: string
    name: string
    error: string
}

export enum HostLogLevel {
    Trace = 0,
    Debug = 1,
    Information = 2,
    Warning = 3,
    Error = 4,
    Critical = 5,
}

export interface DiagnosticLogException {
    type: string
    message: string
    stackTrace?: string
    details?: Dic<string>
}

export interface DiagnosticLogEntry {
    timestamp: string
    level: HostLogLevel
    category: string
    eventId: number
    eventName?: string
    message: string
    template?: string
    properties?: Dic<string>
    exception?: DiagnosticLogException[]
}

export interface DiagnosticLogPage {
    entries: DiagnosticLogEntry[]
    lastSequence: number
    droppedCount: number
}


// Without a delimiter, the host uses the list separator of the user's regional format.
export interface CsvOptions {
    encoding: string
    delimiter?: string
    quoteText: boolean
}

export enum ExportFormat {
    csv = "csv",
    excel = "excel"
}

export interface ExcelOptions {
    includeSummary: boolean
}

// An export to the folder or the workbook that the user picked. The host identifies it by an ID instead of the path.
export interface DataExport {
    id: string
}

export interface ExportedTable {
    name: string
    rowCount: number
    rowsTruncated: boolean
    textTruncated: boolean
}

// A template that comes with Bravo, and the options to apply it with. Without an ID, the host answers that the template
// isn't available.
export interface DateTablesRequest {
    templateId?: string
    options: DateOptions
}

export interface CreateDateTemplateRequest {
    name: string
    configuration?: DateConfiguration
}

export interface ApplicationInfo {
    version: string
    culture: string
}

export interface SettingsResponse {
    settings: Options
    policies: Policies // Only the ones that are set
    problem?: ProblemDetails // Set if Bravo used defaults for settings that it couldn't read
}

export interface ModelInfo {
    totalSize: number
    columnCount: number
    unreferencedColumnCount: number
    culture?: string
    hasAutoDateTables: boolean
    isReadOnly: boolean
    isForReportServer: boolean
    isObfuscated: boolean
    tables: TableInfo[]
    measures: TabularMeasure[]
    source: ModelSource
}

export interface TableInfo {
    name: string
    rowCount: number
    totalSize: number
    isHidden: boolean
    isDateTable: boolean
    isCreatedByManageDates: boolean
    isQueryable: boolean
    columns: ColumnInfo[]
}

export interface ColumnInfo {
    name: string
    dataType: string
    cardinality: number
    totalSize: number
    weight: number
    isHidden: boolean
    isReferenced: boolean
}

// The server and the database that a model comes from. The page only sends it back when it asks to format DAX.
export interface ModelSource {
    compatibilityLevel: number
    serverName?: string
    serverVersion?: string
    serverEdition?: string
    serverMode?: string
    serverLocation?: string
    databaseName?: string
}

// The report to open when the user starts Bravo and the problem to display, if any.
export interface StartupInfo {
    report?: PBIDesktopReport
    problem?: ProblemDetails
}

// A file that the user picked in a native dialog. The host identifies it by an ID instead of its path.
export interface PickedFile {
    id: string
}

export interface BravoUpdate {
    version?: string
    downloadUrl?: string
    changelogUrl?: string
    isNewerVersion: boolean
}

export interface ApiLogSettings {
    messageLevel?: DiagnosticLevelType // Minimum diagnostic level required to log the message
    dataLevel?: DiagnosticLevelType // Minimum diagnostic level required to log the obj data
}

export class Host {

    static DEFAULT_TIMEOUT = 0;

    // The host's limit for a VPAX file or a dictionary, which File Explorer shows as 100 MB. The page checks it before
    // it sends a file, because a browser can report a closed connection instead of the host's response.
    static MAX_FILE_SIZE = 100 * 1024 * 1024;

    address: string;
    apiKey: string | null;
    requests: Dic<ApiRequest>;

    constructor(address: string, apiKey: string | null) {
        this.requests = {};
        this.address = address;
        this.apiKey = apiKey;
    }

    // Functions
    apiCall(action: string, data = {}, options: RequestInit = {}, signinIfRequired = true, logSettings: ApiLogSettings = null, timeout = Host.DEFAULT_TIMEOUT): Promise<any> {

        let debugResponse = debug.catchApiCall(action, data);
        if (debugResponse !== null) return debugResponse;

        let requestId = Utils.Text.uuid();
        let abortController = new AbortController();
        this.requests[requestId] = {
            action: action,
            controller: abortController
        };

        if (!("method" in options))
            options["method"] = "GET";
        
        // A caller can pass a signal of its own to stop only its calls.
        options.signal?.addEventListener("abort", () => this.apiAbortById(requestId));
        if (options.signal?.aborted)
            abortController.abort();

        if (timeout) {
            this.requests[requestId].timeout = window.setTimeout(()=> {
                this.apiAbortById(requestId, "timeout");
            }, timeout);
        }

        let logMessageId = (logSettings ? this.apiLog(action, data, logSettings) : null);

        return Utils.Request.ajax(`${this.address}/${action}`, data, { ...options, signal: abortController.signal }, `Bearer ${this.apiKey}`)
            .then(response => {
                if (logSettings) {
                    logSettings.dataLevel = DiagnosticLevelType.Verbose; //Response data is visible only if Verbose
                    this.apiLog(action, response, logSettings, logMessageId);
                }
                return response;
            })
            .catch(async (response: Response | Error) => {

                let problem;

                //Catch unhandled errors, like an aborted request
                if (response instanceof Error) {

                    let status = Utils.ResponseStatusCode.InternalError;
                    if (Utils.Request.isAbort(response)) {
                        if (requestId in this.requests && this.requests[requestId].aborted == "timeout")
                            status = Utils.ResponseStatusCode.Timeout;
                        else 
                            status = Utils.ResponseStatusCode.Aborted;
                    }

                    problem = {
                        status: status,
                        title: response.message
                    }
                } else {
                    problem = await this.readProblem(response);
                }

                let error = AppError.InitFromProblem(problem);

                if (error.type == AppErrorType.Auth && signinIfRequired) {

                    //Remove the timeout because the call will be re-executed
                    this.apiCallCompleted(requestId); 

                    if (auth.account) {
                        // Try automatic sign-in with saved account (if any)
                        const signinRequest: SignInRequest = {
                            email: auth.account.email,
                            environmentName: auth.account.environmentName,
                            environments: auth.account.environments
                        };
                        return auth.signIn(signinRequest)
                            .then(()=>{
                                return this.apiCall(action, data, options, false, null, timeout);
                            })
                            .catch(error => {
                                throw error;
                            });

                    } else {

                        // Show the sign-in dialog
                        let signinDialog = new PowerBISignin();
                        return signinDialog.show()
                            .then((response: DialogResponse) => {
                                if (response.action == "signin")
                                    return this.apiCall(action, data, options, false, null, timeout);
                                
                                throw error;
                            })
                            .catch(error => {
                                throw error;
                            });
                    }

                } else {
                    throw error;
                }
            })
            .finally(()=>{
                this.apiCallCompleted(requestId);
            });
    }

    async readProblem(response: Response): Promise<ProblemDetails> {
        const isProblem = response.headers.get("Content-Type")?.startsWith("application/problem+json");
        const problem: ProblemDetails = (isProblem ? await response.json() : {});

        return { ...problem, status: response.status };
    }

    apiCallCompleted(requestId: string) {
        if (requestId in this.requests) {
            if ("timeout" in this.requests[requestId])
                window.clearTimeout(this.requests[requestId].timeout);
                
            delete this.requests[requestId];
        }
    }

    apiAbortById(requestId: string, reason: Utils.RequestAbortReason = "user") {
        if (requestId in this.requests) {
            try {
                this.requests[requestId].aborted = reason;
                this.requests[requestId].controller.abort();
            } catch (ignore) {}

            try { logger.log(`${this.requests[requestId].action} ${reason == "user" ? "aborted" : "timeout"}`); } catch (ignore) {}
        }
    }

    apiAbortByAction(action: string, reason: Utils.RequestAbortReason = "user") {
        for (let requestId in this.requests) {
            if (this.requests[requestId].action == action) {
                this.apiAbortById(requestId, reason);
            }
        }
    }

    apiLog(action: string, data: any, settings?: ApiLogSettings, messageId?: string): string {

        let obj: LogMessageObj;
        if (Utils.Obj.isSet(data) && !Utils.Obj.isEmpty(data)) {

            obj = {
                content: data,
            }
            if (settings && settings.dataLevel)
                obj.level = settings.dataLevel;
        }

        let id;
        try { 
            if (messageId) {
                logger.updateLog(messageId, obj);
            } else {
                let messageLevel = (settings && settings.messageLevel ? settings.messageLevel : DiagnosticLevelType.Basic);
                id = logger.log(action, obj, messageLevel); 
            }
        } catch (ignore) {}

        return id;
    }

    /**** APIs ****/

    /* Authentication */
    getEnvironments(email: string) {
        return (<Promise<HostGetEnvironmentsResponse>>this.apiCall("auth/GetEnvironments", { email: email }, {}, false))
            .then(response => response.environments);
    }

    signIn(request?: HostSignInRequest) {
        const logSettings: ApiLogSettings = {};

        return (<Promise<HostSignInResponse>>this.apiCall("auth/SignIn", request || {}, { method: "POST" }, false, logSettings))
            .then(response => response?.account);
    }

    /*signIn(email?: string) {
        const logSettings: ApiLogSettings = {};

        return <Promise<Account>>this.apiCall("auth/SignIn", email ? { email: email } : {}, {}, false, logSettings);
    }*/

    signOut() {
        const logSettings: ApiLogSettings = {};

        return this.apiCall("auth/SignOut", {}, {}, false, logSettings);
    }

    getUserAvatar() {
        return <Promise<string>>this.apiCall("auth/GetUserAvatar", {}, {}, false);
    }



    /* Analyze Model */

    async analyzeVpax(file: File, dictionaryFile?: File) {
        await this.checkFile(file);

        const logSettings: ApiLogSettings = {};

        const formData = new FormData();
        formData.append("file", file, file.name);
        if (dictionaryFile) {
            await this.checkFile(dictionaryFile);
            formData.append("dictionary", dictionaryFile, dictionaryFile.name);
        }

        return <Promise<ModelInfo>>this.apiCall("api/vpax/analyze", {}, { method: "POST", body: formData, headers: { /* IMPORTANT: empty so browser sets multipart boundary */ } }, false, logSettings);
    }

    private async checkFile(file: File) {
        if (file.size > Host.MAX_FILE_SIZE)
            throw AppError.InitFromProblem({ status: Utils.ResponseStatusCode.ContentTooLarge });

        try {
            await file.slice(0, 1).arrayBuffer();
        } catch {
            // The browser refuses to read a file that has changed since the user chose it. If the page sent it anyway,
            // the error would only say "Failed to fetch".
            throw AppError.InitFromProblem({
                status: Utils.ResponseStatusCode.InternalError,
                title: i18n(strings.errorFileNotReadable),
                detail: file.name
            });
        }
    }

    analyzeReport(report: PBIDesktopReport) {
        const logSettings: ApiLogSettings = {};

        return <Promise<ModelInfo>>this.apiCall(`api/power-bi/desktop/reports/${report.id}/analyze`, {}, { method: "POST" }, false, logSettings);
    }
    abortAnalyzeReport(report: PBIDesktopReport) {
        this.apiAbortByAction(`api/power-bi/desktop/reports/${report.id}/analyze`);
    }

    getModelFromDataset(dataset: PBICloudDataset) {
        const logSettings: ApiLogSettings = {};

        return this.validateDatasetConnection(dataset)
            .then(dataset => {
                return this.apiCall("api/GetModelFromDataset", dataset, { method: "POST" }, true, logSettings)
                    .then(database => <[TabularDatabase, PBICloudDataset]>[database, dataset]);
            });
    }
    validateDatasetConnection(dataset: PBICloudDataset): Promise<PBICloudDataset> {
        const logSettings: ApiLogSettings = {};

        const connectionError = (connectionMode: PBICloudDatasetConnectionMode, diagnostic?: any) => {
            let errorKey = `errorDatasetConnection${PBICloudDatasetConnectionMode[connectionMode]}`;
            let message = i18n(errorKey in strings ? (<any>strings)[errorKey] : strings.errorConnectionUnsupported);
            let details = (diagnostic ? JSON.stringify(diagnostic) : null);

            return AppError.InitFromProblemCode(AppProblem.ConnectionUnsupported, message, details);
        };

        return new Promise((resolve, reject) => {
            this.listDatasets()
                .then((datasets: PBICloudDataset[]) => {
                    let foundDataset = dataset;
                    for (let i = 0; i < datasets.length; i++) {
                        if (datasets[i].serverName == dataset.serverName && datasets[i].databaseName == dataset.databaseName) {
                            foundDataset = datasets[i];
                            if (foundDataset.connectionMode == PBICloudDatasetConnectionMode.Supported) {
                                resolve(foundDataset);
                                return;
                            }
                            break;
                        }
                    }

                    this.apiLog("api/GetModelFromDataset", foundDataset, logSettings);
                    reject(connectionError(foundDataset.connectionMode, foundDataset.diagnostic));
                })
                .catch(error => {
                    reject(error);
                });
        });
    }

    listReports() {
        return <Promise<PBIDesktopReport[]>>this.apiCall("api/power-bi/desktop/reports", {}, {}, false);
    }

    listDatasets() {
        const logSettings: ApiLogSettings = {}; 

        return <Promise<PBICloudDataset[]>>this.apiCall("api/ListDatasets", {}, {}, true, logSettings);
    }

    // Returns null if the user cancels the dialog.
    pickVpaxFile(report: PBIDesktopReport) {
        return <Promise<PickedFile | null>>this.apiCall(`api/power-bi/desktop/reports/${report.id}/vpax-files/pick`, {}, { method: "POST" }, false);
    }

    saveVpaxFile(report: PBIDesktopReport, file: PickedFile) {
        return <Promise<void>>this.apiCall(`api/power-bi/desktop/reports/${report.id}/vpax-files/${file.id}/save`, {}, { method: "POST" }, false);
    }
    abortSaveVpaxFile(report: PBIDesktopReport, file: PickedFile) {
        this.apiAbortByAction(`api/power-bi/desktop/reports/${report.id}/vpax-files/${file.id}/save`);
    }

    /* Format DAX */

    // Sends only the expressions, because the service must never get the names of the measures.
    formatDax(measures: TabularMeasure[], options: FormatOptions, source: ModelSource, signal?: AbortSignal) {
        const logSettings: ApiLogSettings = {};
        const request = {
            expressions: measures.map(measure => measure.expression),
            options: options,
            source: source
        };

        return <Promise<FormattedExpression[]>>this.apiCall("api/dax/format", request, { method: "POST", signal: signal }, false, logSettings);
    }

    // Writes all the measures or none of them, and returns the ones that worked before but no longer do. It can take as
    // long as a data refresh. Aborting it discards the changes that the engine hasn't accepted yet.
    updateMeasures(report: PBIDesktopReport, measures: MeasureUpdate[], lineBreakStyle: LineBreakStyle, signal: AbortSignal) {
        const logSettings: ApiLogSettings = {};
        const request = { measures: measures, lineBreakStyle: lineBreakStyle };

        return <Promise<BrokenMeasure[]>>this.apiCall(`api/power-bi/desktop/reports/${report.id}/measures`, request, { method: "PATCH", signal: signal }, false, logSettings);
    }

    /* Export Data */

    // Asks the user for a folder, and whether to replace the files that it already has. Returns null if the user cancels.
    createCsvExport(report: PBIDesktopReport, tableNames: string[], options: CsvOptions, signal: AbortSignal) {
        const request = { tableNames: tableNames, options: options };

        return <Promise<DataExport | null>>this.apiCall(`api/power-bi/desktop/reports/${report.id}/csv-exports`, request, { method: "POST", signal: signal }, false);
    }

    // Asks the user for a workbook, and whether to replace it if it exists. Returns null if the user cancels.
    createExcelExport(report: PBIDesktopReport, tableNames: string[], options: ExcelOptions, signal: AbortSignal) {
        const request = { tableNames: tableNames, options: options };

        return <Promise<DataExport | null>>this.apiCall(`api/power-bi/desktop/reports/${report.id}/excel-exports`, request, { method: "POST", signal: signal }, false);
    }

    // Can take minutes. Aborting it cancels the export.
    runExport(dataExport: DataExport, signal: AbortSignal) {
        return <Promise<ExportedTable[]>>this.apiCall(`api/exports/${dataExport.id}/run`, {}, { method: "POST", signal: signal }, false);
    }

    // Returns the table that is being exported, or null before the first one.
    getExportedTable(dataExport: DataExport) {
        return <Promise<ExportedTable | null>>this.apiCall(`api/exports/${dataExport.id}`, {}, {}, false);
    }

    // Opens the workbook, or the folder of the CSV files.
    openExport(dataExport: DataExport) {
        return <Promise<void>>this.apiCall(`api/exports/${dataExport.id}/open`, {}, { method: "POST" }, false);
    }

    /* Manage Dates */
    // The options that were last applied to the report come first, if any. The others are the ones of each template.
    getReportDateConfigurations(report: PBIDesktopReport, signal?: AbortSignal) {
        return <Promise<DateConfiguration[]>>this.apiCall(this.getDateConfigurationsPath(report), {}, { signal }, false);
    }

    // Returns the statuses in the same order as the names.
    checkDateTableNames(report: PBIDesktopReport, names: string[], signal?: AbortSignal) {
        return <Promise<TableNameStatus[]>>this.apiCall(`${this.getDateConfigurationsPath(report)}/check-table-names`, { names }, { method: "POST", signal }, false);
    }

    // Can take minutes. Aborting it cancels the changes, unless Power BI Desktop has already accepted them.
    applyDates(report: PBIDesktopReport, request: DateTablesRequest, signal: AbortSignal) {
        return <Promise<void>>this.apiCall(`${this.getDateConfigurationsPath(report)}/apply`, request, { method: "POST", signal }, false);
    }

    previewDates(report: PBIDesktopReport, request: DateTablesRequest, signal: AbortSignal) {
        return <Promise<ModelChanges>>this.apiCall(`${this.getDateConfigurationsPath(report)}/preview`, request, { method: "POST", signal }, false);
    }

    // Returns some rows of the date table. Faster than a complete preview, because it doesn't list the changes to the measures.
    getDatesSample(report: PBIDesktopReport, request: DateTablesRequest, signal: AbortSignal) {
        return <Promise<SampleRow[]>>this.apiCall(`${this.getDateConfigurationsPath(report)}/sample`, request, { method: "POST", signal }, false);
    }

    private getDateConfigurationsPath(report: PBIDesktopReport) {
        return `api/power-bi/desktop/reports/${report.id}/date-configurations`;
    }

    /* Application */

    getApplication() {
        return <Promise<ApplicationInfo>>this.apiCall("api/application", {}, {}, false);
    }

    changeTheme(theme: ThemeType) {
        return this.apiCall("api/ChangeTheme", { theme: theme });
    }

    // The first call returns how Bravo was started. Later calls stay pending until the user starts Bravo again.
    waitForStartup() {
        return <Promise<StartupInfo>>this.apiCall("api/startup/wait", {}, { method: "POST" }, false);
    }

    getSettings() {
        return <Promise<SettingsResponse>>this.apiCall("api/settings", {}, {}, false);
    }

    saveSettings(settings: Options) {
        return this.apiCall("api/settings", settings, { method: "PUT" }, false);
    }

    navigateTo(url: string) {
        return this.apiCall("api/links/open", { address: url }, { method: "POST" }, false);
    }

    getDiagnostics(after: number, max: number) {
        return <Promise<DiagnosticLogPage>>this.apiCall("api/GetDiagnostics", { after: after, max: max });
    }

    getCurrentVersion() {
        return <Promise<BravoUpdate>>this.apiCall("api/GetCurrentVersion");
    }

    fileSystemOpen(path: string) {
        return this.apiCall("api/FileSystemOpen", { path: path });
    }

    // Returns null if the user cancels the dialog.
    pickPbixFile() {
        return <Promise<PickedFile | null>>this.apiCall("api/power-bi/desktop/files/pick", {}, { method: "POST" }, false);
    }

    // Returns null if the user closes Power BI Desktop before the report has loaded.
    openPbixFile(file: PickedFile) {
        return <Promise<PBIDesktopReport | null>>this.apiCall(`api/power-bi/desktop/files/${file.id}/open`, {}, { method: "POST" }, false);
    }
    abortOpenPbixFile(file: PickedFile) {
        this.apiAbortByAction(`api/power-bi/desktop/files/${file.id}/open`);
    }

    updateProxyCredentials() {
        return <Promise<boolean>>this.apiCall("api/UpdateProxyCredentials")
            .then(response => (response !== null));
    } 

    deleteProxyCredentials() {
        this.apiCall("api/DeleteProxyCredentials");
    }

    openCredentialsManager() {
        this.apiCall("api/OpenControlPanelItem", { canonicalName: "/name Microsoft.CredentialManager /page ?SelectedVault=CredmanVault" });
    }

    /* Templates Development */

    getDateConfigurations() {
        return <Promise<DateConfiguration[]>>this.apiCall("TemplateDevelopment/GetConfigurations");
    }

    getOrganizationTemplates() {
        return this.apiCall("TemplateDevelopment/GetOrganizationCustomPackages")
            .then((templates: DateTemplate[]) => templates && sanitizeTemplates(templates));
    }

    browseDateTemplate(includeWorkspaces = true) {

        return this.apiCall("TemplateDevelopment/BrowseUserCustomPackage", { includeWorkspaces: includeWorkspaces})
            .then((template: DateTemplate) => template && sanitizeTemplates([template])[0]);
    }

    createDateTemplate(request: CreateDateTemplateRequest) {
        return this.apiCall("TemplateDevelopment/CreateWorkspace", request, { method: "POST" })
            .then((template: DateTemplate) => template && sanitizeTemplates([template])[0]);
    }

    verifyDateTemplate(template: DateTemplate) {
        return <Promise<DateTemplate>>this.apiCall("TemplateDevelopment/ValidateCustomPackage", template, { method: "POST" }); 
    }

    editDateTemplate(path: string) {
        return this.apiCall("TemplateDevelopment/ConfigureWorkspace", { workspacePath: path, openCodeWorkspace: true });
    }
}
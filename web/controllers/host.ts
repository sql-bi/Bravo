/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { Dispatchable } from '../helpers/dispatchable';
import { Dic, Utils } from '../helpers/utils';
import { debug, logger, notificationCenter } from '../main';
import { DocType } from '../model/doc';
import { AppError, AppProblem } from '../model/exceptions';
import { PBICloudDataset, PBICloudDatasetConnectionMode } from '../model/pbi-dataset';
import { FormattedMeasure, TabularDatabase, TabularDatabaseServer, TabularMeasure, TabularTable } from '../model/tabular';
import { Account } from './auth';
import * as hostApi from '../generated/bravo';
import { connectHost } from './host-fetch';
import { FormatDaxOptions, Options } from './options';
import { Notify } from './notifications';
import { PBIDesktopReport } from '../model/pbi-report';
import { i18n } from '../model/i18n';
import { strings } from '../model/strings';
import { LogMessageObj } from './logger';
import { DateConfiguration, DateTemplate, sanitizeTemplates, TableValidation } from '../model/dates';
import { ModelChanges } from '../model/model-changes';
import { CloudEnvironment } from '../model/pbi-cloud';

interface ApiRequest {
    action: string
    controller: AbortController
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
export interface FormatDaxRequest {
    options: FormatDaxRequestOptions
    measures: TabularMeasure[]
}

export interface FormatDaxRequestOptions extends TabularDatabaseServer, FormatDaxOptions {
    databaseName?: string
}

export interface UpdatePBIDesktopReportRequest{
    report: PBIDesktopReport
    measures: FormattedMeasure[]
}

export interface UpdatePBICloudDatasetRequest{
    dataset: PBICloudDataset
    measures: FormattedMeasure[]
}

export interface DatabaseUpdateResult {
    etag?: string
}

export enum ExportDataFormat {
    Csv = "Csv",
    Xlsx = "Xlsx"
}

export enum ExportDataStatus {
    Unknown = 0, 
    Running = 1, 
    Completed = 2, 
    Canceled = 3, 
    Failed = 4, 
    Truncated = 5
}

export interface ExportDataTable {
    status: ExportDataStatus
    name?: string
    rows: number
}
export interface ExportDataJob {
    status: ExportDataStatus
    tables?: ExportDataTable[]
    path?: string
}

export interface ExportDelimitedTextSettings {
    tables: TabularTable[]
    unicodeEncoding: boolean
    delimiter?: string
    quoteStringFields: boolean
}

export interface ExportExcelSettings {
    tables: TabularTable[]
    createExportSummary: boolean
}
export interface ExportDelimitedTextFromPBIReportRequest{
    settings: ExportDelimitedTextSettings
    report: PBIDesktopReport
}
export interface ExportDelimitedTextFromPBICloudDatasetRequest{
    settings: ExportDelimitedTextSettings
    dataset: PBICloudDataset
}

export interface ExportExcelFromPBIReportRequest{
    settings: ExportExcelSettings
    report:	PBIDesktopReport
}

export interface ExportExcelFromPBICloudDatasetRequest{
    settings: ExportExcelSettings
    dataset: PBICloudDataset
}

export interface ManageDatesPBIDesktopReportConfigurationRequest {
    configuration: DateConfiguration
    report: PBIDesktopReport
}
export interface ManageDatesPreviewChangesFromPBIDesktopReportRequest {
    settings: {
        configuration: DateConfiguration
        previewRows: number
    }
    report: PBIDesktopReport
}

export interface CreateDateTemplateRequest {
    name: string
    configuration?: DateConfiguration
}

export interface ApiLogSettings {
    messageLevel?: hostApi.DiagnosticLevel // Minimum diagnostic level required to log the message
    dataLevel?: hostApi.DiagnosticLevel // Minimum diagnostic level required to log the obj data
}

export class Host extends Dispatchable {

    static DEFAULT_TIMEOUT = 0;

    address: string;
    token: string;
    requests: Dic<ApiRequest>;

    constructor(address: string, token: string) {
        super();
        this.requests = {};
        this.address = address;
        this.token = token;
        connectHost({ address: address, token: token });
    }

    // Functions

    /**
     * A call to an action of the 1.0.x host for which the host API has no route yet. It sends no request and
     * rejects with an AppError that says that the feature is not available. When a feature gets its routes, its
     * calls move to apiClientCall. Until then the signature stays as the callers use it.
     */
    apiCall(action: string, data = {}, options: RequestInit = {}, signinIfRequired = true, logSettings: ApiLogSettings = null, timeout = Host.DEFAULT_TIMEOUT): Promise<any> {

        let debugResponse = debug.catchApiCall(action, data);
        if (debugResponse !== null) return debugResponse;

        // Reject in a later task, as the response to a real request would: a caller can rely on running its next
        // statements before the rejection
        return new Promise((resolve, reject) => {
            window.setTimeout(() => reject(AppError.InitFromNotAvailable()), 0);
        });
    }

    /**
     * Calls a function of the generated client. The request is registered under the name of its operation, so
     * that apiAbortByAction can abort it: aborting the request is how the web UI cancels an operation of the
     * host. A failure rejects with an AppError.
     */
    apiClientCall<T>(operation: string, call: (init: RequestInit) => Promise<T>): Promise<T> {

        let requestId = Utils.Text.uuid();
        let abortController = new AbortController();
        this.requests[requestId] = {
            action: operation,
            controller: abortController
        };

        return call({ signal: abortController.signal })
            .catch((error: Error) => {
                throw AppError.InitFromCallError(error);
            })
            .finally(() => {
                this.apiCallCompleted(requestId);
            });
    }

    apiCallCompleted(requestId: string) {
        delete this.requests[requestId];
    }

    apiAbortById(requestId: string) {
        if (requestId in this.requests) {
            try {
                this.requests[requestId].controller.abort();
            } catch (ignore) {}

            try { logger.log(`${this.requests[requestId].action} aborted`); } catch (ignore) {}
        }
    }

    apiAbortByAction(actions: string | string[]) {
        for (let requestId in this.requests) {
            if (Utils.Obj.isArray(actions) ? actions.indexOf(this.requests[requestId].action) >= 0 : actions == this.requests[requestId].action) {
                this.apiAbortById(requestId);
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
                let messageLevel = (settings && settings.messageLevel ? settings.messageLevel : hostApi.DiagnosticLevel.Basic);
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

    getModelFromVpax(file: File, dictionaryFile?: File) {
        const logSettings: ApiLogSettings = {};

        const formData = new FormData();
        formData.append("files", file, file.name);
        if (dictionaryFile)
            formData.append("files", dictionaryFile, dictionaryFile.name);

        return <Promise<TabularDatabase>>this.apiCall("api/GetModelFromVpax", {}, { method: "POST", body: formData, headers: { /* IMPORTANT: empty so browser sets multipart boundary */ } }, true, logSettings);
    }

    getModelFromReport(report: PBIDesktopReport)  {
        const logSettings: ApiLogSettings = {};

        return this.validateReportConnection(report)
            .then(report => {
                return this.apiCall("api/GetModelFromReport", report, { method: "POST" }, true, logSettings)
                    .then(database => <[TabularDatabase, PBIDesktopReport]>[database, report]);
            });
    }

    validateReportConnection(report: PBIDesktopReport): Promise<PBIDesktopReport> {
        const logSettings: ApiLogSettings = {};

        // The string keys are errorReportConnection + the DesktopReportConnectionMode name of the host
        const connectionError = (connectionMode: hostApi.DesktopReportConnectionMode) => {
            let errorKey = `errorReportConnection${connectionMode}`;
            let message = i18n(errorKey in strings ? (<any>strings)[errorKey] : strings.errorConnectionUnsupported);

            return AppError.InitFromProblemCode(AppProblem.ConnectionUnsupported, message);
        };

        return new Promise((resolve, reject) => {
            if (report.connectionMode == hostApi.DesktopReportConnectionMode.Supported) {
                resolve(report);
            } else {
                this.apiLog("api/GetModelFromReport", report, logSettings);
                reject(connectionError(report.connectionMode));
            }
        });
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
        return this.apiClientCall("ListDesktopReports", init => hostApi.listDesktopReports(init));
    }

    listDatasets() {
        const logSettings: ApiLogSettings = {}; 

        return <Promise<PBICloudDataset[]>>this.apiCall("api/ListDatasets", {}, {}, true, logSettings);
    }

    exportVpax(datasource: PBIDesktopReport | PBICloudDataset, type: DocType) {
        return <Promise<boolean>>this.apiCall(`api/ExportVpaxFrom${type == DocType.dataset ? "Dataset" : "Report"}`, datasource, { method: "POST" })
            .then(response => (response !== null));
    }
    abortExportVpax(type: DocType) {
        this.apiAbortByAction(`api/ExportVpaxFrom${type == DocType.dataset ? "Dataset" : "Report"}`);
    }

    /* Format DAX */

    formatDax(request: FormatDaxRequest) {
        const logSettings: ApiLogSettings = {};

        return <Promise<FormattedMeasure[]>>this.apiCall("api/FormatDax", request, { method: "POST" }, true, logSettings);
    }
    abortFormatDax(type: DocType) {
        this.apiAbortByAction(["api/FormatDax", `api/Update${type == DocType.dataset ? "Dataset" : "Report"}`]);
    }

    updateModel(request: UpdatePBIDesktopReportRequest | UpdatePBICloudDatasetRequest, type: DocType) {
        const logSettings: ApiLogSettings = {};
        
        return <Promise<DatabaseUpdateResult>>this.apiCall(`api/Update${type == DocType.dataset ? "Dataset" : "Report"}`, request, { method: "POST" }, true, logSettings);
    }

    /* Export Data */

    exportData(request: ExportDelimitedTextFromPBIReportRequest | ExportDelimitedTextFromPBICloudDatasetRequest | ExportExcelFromPBIReportRequest | ExportExcelFromPBICloudDatasetRequest, format: ExportDataFormat, type: DocType) {
        return <Promise<ExportDataJob>>this.apiCall(`api/Export${format}From${type == DocType.dataset ? "Dataset" : "Report"}`, request, { method: "POST" }, true, null, 0);
    }

    queryExportData(datasource: PBIDesktopReport | PBICloudDataset, type: DocType) {
        return <Promise<ExportDataJob>>this.apiCall(`api/QueryExportFrom${type == DocType.dataset ? "Dataset" : "Report"}`, datasource, { method: "POST" });
    }

    abortExportData(type: DocType) {

        let actions: string[] = [];
        Object.values(ExportDataFormat).forEach(format => {
            actions.push(`api/Export${format}From${type == DocType.dataset ? "Dataset" : "Report"}`);
        });
        this.apiAbortByAction(actions);
    }

    /* Manage Dates */
    manageDatesGetConfigurations(datasource: PBIDesktopReport) {
        return <Promise<DateConfiguration[]>>this.apiCall("ManageDates/GetConfigurationsForReport", datasource, { method: "POST" });
    }

    manageDatesValidateTableNames(request: ManageDatesPBIDesktopReportConfigurationRequest) {
        return <Promise<DateConfiguration>>this.apiCall("ManageDates/ValidateConfigurationForReport", request, { method: "POST" });
    }

    manageDatesPreviewChanges(request: ManageDatesPreviewChangesFromPBIDesktopReportRequest) {
        return <Promise<ModelChanges>>this.apiCall("ManageDates/GetPreviewChangesFromReport", request, { method: "POST" });
    }

    abortManageDatesPreviewChanges() {
        this.apiAbortByAction("ManageDates/GetPreviewChangesFromReport");
    }

    manageDatesUpdate(request: ManageDatesPBIDesktopReportConfigurationRequest) {
        return this.apiCall("ManageDates/UpdateReport", request, { method: "POST" });
    }

    abortManageDatesUpdate() {
        this.apiAbortByAction("ManageDates/UpdateReport");
    }

    /* Application */

    getOptions() {
        return this.apiClientCall("GetOptions", init => hostApi.getOptions(init))
            .then(userOptions => <Options>userOptions);
    }

    // When the host cannot save the options, it keeps the previous ones while the options dialog still shows the
    // change: a notification tells the user
    updateOptions(options: Options) {
        return this.apiClientCall("UpdateOptions", init => hostApi.updateOptions(options, init))
            .then(() => true)
            .catch((error: AppError) => {
                if (error.code === hostApi.ProblemCode.SettingsSaveFailed) {
                    logger.logError(error);
                    notificationCenter.add(new Notify(error.message, null, null, true, true));
                }
                return false;
            });
    }

    // Opens a URL in the default browser, through POST /browser/open. Callers do not wait for the result: a
    // failure, such as a URL that is not on a trusted site, is only logged.
    navigateTo(url: string) {
        return this.apiClientCall("OpenInBrowser", init => hostApi.openInBrowser({ address: url }, init))
            .catch((error: AppError) => logger.logError(error));
    }

    getLog(after: number) {
        return this.apiClientCall("GetLog", init => hostApi.getLog({ after: after }, init));
    }

    getLatestRelease() {
        return this.apiClientCall("GetLatestRelease", init => hostApi.getLatestRelease(init));
    }

    fileSystemOpen(path: string) {
        return this.apiCall("api/FileSystemOpen", { path: path });
    }

    // The host shows the Windows dialog that opens a file of the type, and responds when the user has closed it:
    // with the path of the chosen file, or with none when the user cancelled
    chooseFile(type: hostApi.FileType) {
        return this.apiClientCall("ChooseFile", init => hostApi.chooseFile({ type: type }, init))
            .then(result => result.path);
    }

    // Power BI Desktop opens the file, and the host responds with its report once Power BI Desktop has loaded it,
    // which can take minutes, or with none when Power BI Desktop closed before, as when the user closed it.
    // abortOpenDesktopReport stops the wait, not Power BI Desktop
    openDesktopReport(path: string) {
        return this.apiClientCall("OpenDesktopReport", init => hostApi.openDesktopReport({ path: path }, init))
            .then(result => result.report);
    }
    abortOpenDesktopReport() {
        this.apiAbortByAction("OpenDesktopReport");
    }

    // The host shows the Windows credential dialog and responds when the user has closed it. The response says
    // whether the user entered credentials, which the host stores in the Windows Credential Manager
    promptProxyCredentials() {
        return this.apiClientCall("PromptProxyCredentials", init => hostApi.promptProxyCredentials(init))
            .then(result => result.entered);
    }

    deleteProxyCredentials() {
        return this.apiClientCall("DeleteProxyCredentials", init => hostApi.deleteProxyCredentials(init));
    }

    /* Templates Development */

    getDateConfigurations() {
        return <Promise<DateConfiguration[]>>this.apiCall("TemplateDevelopment/GetConfigurations");
    }

    getDateConfigurationFromPackage(path: string) {
        return <Promise<DateConfiguration>>this.apiCall("TemplateDevelopment/GetPackageConfiguration", { path: path });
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
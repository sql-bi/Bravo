/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { Dispatchable } from '../helpers/dispatchable';
import { Dic, Utils } from '../helpers/utils';
import { auth, debug, logger, notificationCenter } from '../main';
import { DocType } from '../model/doc';
import { AppError, AppProblem } from '../model/exceptions';
import { findSemanticModel, SemanticModel } from '../model/semantic-model';
import { FormattedMeasure, TabularDatabase, TabularDatabaseServer, TabularMeasure, TabularTable } from '../model/tabular';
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
import { PowerBISignin } from '../view/powerbi-signin';
import { DialogResponse } from '../view/dialog';

interface ApiRequest {
    action: string
    controller: AbortController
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

export interface UpdateSemanticModelRequest{
    semanticModel: SemanticModel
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
export interface ExportDelimitedTextFromSemanticModelRequest{
    settings: ExportDelimitedTextSettings
    semanticModel: SemanticModel
}

export interface ExportExcelFromPBIReportRequest{
    settings: ExportExcelSettings
    report:	PBIDesktopReport
}

export interface ExportExcelFromSemanticModelRequest{
    settings: ExportExcelSettings
    semanticModel: SemanticModel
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

    // The pending sign-in prompt, if any. Calls that get SignInRequired while it is pending share it, so only
    // one sign-in dialog opens
    signInPrompt: Promise<boolean> = null;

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

    /**
     * Calls a generated client function that requires a signed-in Power BI account. Waits for the startup
     * sign-in first. If the host responds with SignInRequired, prompts the user to sign in and retries once.
     * If the user doesn't sign in, rejects with the original error. This is the only place where a missing
     * sign-in opens the sign-in dialog.
     */
    callWithSignIn<T>(operation: string, call: (init: RequestInit) => Promise<T>): Promise<T> {

        return auth.startupSignIn
            .then(() => this.apiClientCall(operation, call))
            .catch((error: AppError) => {
                if (error.code !== hostApi.ProblemCode.SignInRequired)
                    throw error;

                return this.promptSignIn().then(signedIn => {
                    if (!signedIn)
                        throw error;

                    return this.apiClientCall(operation, call);
                });
            });
    }

    /**
     * Signs in after the host responded with SignInRequired. If the web UI still showed an account, signs that
     * account in again, and the host shows its sign-in window. Otherwise shows the sign-in dialog. Resolves
     * with false if the user closed the window or the dialog.
     */
    promptSignIn(): Promise<boolean> {

        if (!this.signInPrompt) {

            const account = auth.account;
            auth.markSignedOut();

            const prompt = (account ?
                auth.signIn({ email: account.userPrincipalName, environmentName: account.environmentName, environments: account.environments }) :
                new PowerBISignin().show()
                    .then((response: DialogResponse) => response.action == "signin")
            );

            this.signInPrompt = prompt.finally(() => {
                this.signInPrompt = null;
            });
        }

        return this.signInPrompt;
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

    /* Sign-in */

    // Returns the Power BI environments of the account with this email address, or an empty list if the
    // service doesn't know the account
    discoverServiceEnvironments(email: string) {
        return this.apiClientCall("DiscoverServiceEnvironments", init => hostApi.discoverServiceEnvironments({ email: email }, init));
    }

    // The host shows the Windows sign-in window, or opens the sign-in page in the system browser, and responds
    // once the user signs in or closes the window, which can take minutes. The result is the account, or
    // undefined if the user closed the window. abortSignIn stops waiting
    signIn(request: hostApi.SignInRequest) {

        // The host runs one sign-in at a time and rejects a second one with SignInInProgress, so the request
        // waits for the startup sign-in. The wait is inside the registered call: if abortSignIn runs meanwhile,
        // fetch gets an aborted signal and sends nothing
        return this.apiClientCall("SignIn", init => auth.startupSignIn.then(() => hostApi.signIn(request, init)))
            .then(result => result.account);
    }
    abortSignIn() {
        this.apiAbortByAction("SignIn");
    }

    // Signs in silently with the tokens that the host cached. The result is undefined if the sign-in needs user
    // interaction
    signInSilently(request: hostApi.SignInRequest) {
        return this.apiClientCall("SignInSilently", init => hostApi.signInSilently(request, init))
            .then(result => result.account);
    }

    signOut() {
        return this.apiClientCall("SignOut", init => hostApi.signOut(init));
    }

    // Returns the picture of the signed-in account as a data URL, or undefined if the account has no picture
    getAccountPicture() {
        return this.apiClientCall("GetAccountPicture", init => hostApi.getAccountPicture(init))
            .then(result => result.picture);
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

    getModelFromSemanticModel(model: SemanticModel) {
        const logSettings: ApiLogSettings = {};

        return this.validateSemanticModelConnection(model)
            .then(model => {
                return this.apiCall("api/GetModelFromDataset", model, { method: "POST" }, true, logSettings)
                    .then(database => <[TabularDatabase, SemanticModel]>[database, model]);
            });
    }

    /**
     * Returns the model as the host currently lists it. A document keeps the model it was opened with, whose
     * name and connection mode may be stale; a model opened by an activation has only its ID. Rejects with the
     * reason if the host no longer lists the model or the application can't open it.
     */
    validateSemanticModelConnection(model: SemanticModel): Promise<SemanticModel> {
        const logSettings: ApiLogSettings = {};

        return this.listSemanticModels()
            .then(models => {
                const listed = findSemanticModel(models, model.id);
                if (listed && listed.connectionMode == hostApi.SemanticModelConnectionMode.Supported)
                    return listed;

                this.apiLog("api/GetModelFromDataset", listed ?? model, logSettings);

                // The string key is errorDatasetConnection followed by the host's SemanticModelConnectionMode name
                const errorKey = (listed ? `errorDatasetConnection${listed.connectionMode}` : "errorDatasetNotFound");
                const message = i18n(errorKey in strings ? (<any>strings)[errorKey] : strings.errorConnectionUnsupported);

                throw AppError.InitFromProblemCode(AppProblem.ConnectionUnsupported, message);
            });
    }

    listReports() {
        return this.apiClientCall("ListDesktopReports", init => hostApi.listDesktopReports(init));
    }

    // Returns the semantic models of the signed-in account. The host reads them from the Power BI service on
    // every call. Prompts the user to sign in if no account is signed in
    listSemanticModels() {
        return this.callWithSignIn("ListSemanticModels", init => hostApi.listSemanticModels(init));
    }

    exportVpax(datasource: PBIDesktopReport | SemanticModel, type: DocType) {
        return <Promise<boolean>>this.apiCall(`api/ExportVpaxFrom${type == DocType.semanticModel ? "Dataset" : "Report"}`, datasource, { method: "POST" })
            .then(response => (response !== null));
    }
    abortExportVpax(type: DocType) {
        this.apiAbortByAction(`api/ExportVpaxFrom${type == DocType.semanticModel ? "Dataset" : "Report"}`);
    }

    /* Format DAX */

    formatDax(request: FormatDaxRequest) {
        const logSettings: ApiLogSettings = {};

        return <Promise<FormattedMeasure[]>>this.apiCall("api/FormatDax", request, { method: "POST" }, true, logSettings);
    }
    abortFormatDax(type: DocType) {
        this.apiAbortByAction(["api/FormatDax", `api/Update${type == DocType.semanticModel ? "Dataset" : "Report"}`]);
    }

    updateModel(request: UpdatePBIDesktopReportRequest | UpdateSemanticModelRequest, type: DocType) {
        const logSettings: ApiLogSettings = {};
        
        return <Promise<DatabaseUpdateResult>>this.apiCall(`api/Update${type == DocType.semanticModel ? "Dataset" : "Report"}`, request, { method: "POST" }, true, logSettings);
    }

    /* Export Data */

    exportData(request: ExportDelimitedTextFromPBIReportRequest | ExportDelimitedTextFromSemanticModelRequest | ExportExcelFromPBIReportRequest | ExportExcelFromSemanticModelRequest, format: ExportDataFormat, type: DocType) {
        return <Promise<ExportDataJob>>this.apiCall(`api/Export${format}From${type == DocType.semanticModel ? "Dataset" : "Report"}`, request, { method: "POST" }, true, null, 0);
    }

    queryExportData(datasource: PBIDesktopReport | SemanticModel, type: DocType) {
        return <Promise<ExportDataJob>>this.apiCall(`api/QueryExportFrom${type == DocType.semanticModel ? "Dataset" : "Report"}`, datasource, { method: "POST" });
    }

    abortExportData(type: DocType) {

        let actions: string[] = [];
        Object.values(ExportDataFormat).forEach(format => {
            actions.push(`api/Export${format}From${type == DocType.semanticModel ? "Dataset" : "Report"}`);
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
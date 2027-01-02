/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { ExceptionDetails, Host, ProblemDetails } from '../controllers/host';
import { Dic, Utils } from '../helpers/utils';
import { app, logger, telemetry } from '../main';
import { I18n, i18n } from '../model/i18n';
import { pii } from './pii';
import { strings } from './strings';

// The errors that the page raises itself. The API identifies its own errors by the type of their problem details.
export enum AppProblem {
    TOMDatabaseUpdateErrorMeasure = 104
}

export const accountNotFoundProblem = "https://docs.sqlbi.com/bravo/problems/power-bi/service/account-not-found";
export const settingsReadFailedProblem = "https://docs.sqlbi.com/bravo/problems/settings/read-failed";
export const dateTemplateFileNotFoundProblem = "https://docs.sqlbi.com/bravo/problems/manage-dates/template-file-not-found";
export const signInRequiredProblem = "https://docs.sqlbi.com/bravo/problems/power-bi/service/sign-in-required";

// The localized message for each type of problem that the API reports.
const problemMessages: Dic<strings> = {
    "https://docs.sqlbi.com/bravo/problems/analysis-services/access-denied": strings.errorAnalysisServicesAccessDenied,
    "https://docs.sqlbi.com/bravo/problems/analysis-services/administrator-required": strings.sceneUnsupportedReasonAdministratorPermissionRequired,
    "https://docs.sqlbi.com/bravo/problems/analysis-services/connection-failed": strings.errorAnalysisServicesConnectionFailed,
    "https://docs.sqlbi.com/bravo/problems/analysis-services/data-changed": strings.errorAnalysisServicesDataChanged,
    "https://docs.sqlbi.com/bravo/problems/analysis-services/database-not-found": strings.errorAnalysisServicesDatabaseNotFound,
    "https://docs.sqlbi.com/bravo/problems/analysis-services/query-failed": strings.errorAnalysisServicesQueryFailed,
    "https://docs.sqlbi.com/bravo/problems/analysis-services/read-failed": strings.errorAnalysisServicesReadFailed,
    "https://docs.sqlbi.com/bravo/problems/analysis-services/sign-in-canceled": strings.errorAnalysisServicesSignInCanceled,
    "https://docs.sqlbi.com/bravo/problems/analysis-services/unsupported-model": strings.errorAnalysisServicesUnsupportedModel,
    "https://docs.sqlbi.com/bravo/problems/analysis-services/update-failed": strings.errorAnalysisServicesUpdateFailed,
    "https://docs.sqlbi.com/bravo/problems/analysis-services/update-unconfirmed": strings.errorAnalysisServicesUpdateUnconfirmed,
    "https://docs.sqlbi.com/bravo/problems/export-data/file-name-too-long": strings.errorExportDataFileNameTooLong,
    "https://docs.sqlbi.com/bravo/problems/export-data/tables-not-found": strings.errorExportDataTablesNotFound,
    "https://docs.sqlbi.com/bravo/problems/export-data/write-failed": strings.errorExportDataWriteFailed,
    "https://docs.sqlbi.com/bravo/problems/files/file-not-found": strings.errorFileNotFound,
    "https://docs.sqlbi.com/bravo/problems/files/file-open-failed": strings.errorFileOpenFailed,
    "https://docs.sqlbi.com/bravo/problems/files/folder-not-found": strings.errorPathNotFound,
    "https://docs.sqlbi.com/bravo/problems/files/folder-open-failed": strings.errorFolderOpenFailed,
    "https://docs.sqlbi.com/bravo/problems/format-dax/measures-changed": strings.errorFormatDaxMeasuresChanged,
    "https://docs.sqlbi.com/bravo/problems/format-dax/not-connected": strings.errorFormatDaxNotConnected,
    "https://docs.sqlbi.com/bravo/problems/format-dax/not-responding": strings.errorFormatDaxNotResponding,
    "https://docs.sqlbi.com/bravo/problems/format-dax/proxy-authentication-required": strings.errorFormatDaxProxyAuthenticationRequired,
    "https://docs.sqlbi.com/bravo/problems/format-dax/service-unavailable": strings.errorFormatDaxServiceUnavailable,
    "https://docs.sqlbi.com/bravo/problems/links/open-failed": strings.errorLinkOpenFailed,
    "https://docs.sqlbi.com/bravo/problems/links/untrusted-site": strings.errorLinkUntrustedSite,
    "https://docs.sqlbi.com/bravo/problems/manage-dates/configuration-not-readable": strings.errorManageDatesConfigurationNotReadable,
    "https://docs.sqlbi.com/bravo/problems/manage-dates/organization-templates-not-readable": strings.errorManageDatesOrganizationTemplatesNotReadable,
    "https://docs.sqlbi.com/bravo/problems/manage-dates/table-name-not-available": strings.errorManageDatesTableNameNotAvailable,
    "https://docs.sqlbi.com/bravo/problems/manage-dates/template-failed": strings.errorManageDateTemplateError,
    "https://docs.sqlbi.com/bravo/problems/manage-dates/template-name-not-unique": strings.errorManageDatesTemplateNameNotUnique,
    "https://docs.sqlbi.com/bravo/problems/manage-dates/template-not-found": strings.errorManageDatesTemplateNotFound,
    "https://docs.sqlbi.com/bravo/problems/manage-dates/template-not-readable": strings.errorManageDatesTemplateNotReadable,
    "https://docs.sqlbi.com/bravo/problems/manage-dates/workspace-already-exists": strings.errorManageDatesWorkspaceAlreadyExists,
    "https://docs.sqlbi.com/bravo/problems/manage-dates/workspace-file-not-found": strings.errorManageDatesWorkspaceFileNotFound,
    "https://docs.sqlbi.com/bravo/problems/manage-dates/workspace-not-writable": strings.errorManageDatesWorkspaceNotWritable,
    "https://docs.sqlbi.com/bravo/problems/manage-dates/workspace-package-not-found": strings.errorManageDatesWorkspacePackageNotFound,
    "https://docs.sqlbi.com/bravo/problems/policies/discovery-address-read-failed": strings.errorPoliciesDiscoveryAddressReadFailed,
    "https://docs.sqlbi.com/bravo/problems/policies/invalid-discovery-address": strings.errorPoliciesInvalidDiscoveryAddress,
    "https://docs.sqlbi.com/bravo/problems/policies/read-failed": strings.errorPoliciesReadFailed,
    "https://docs.sqlbi.com/bravo/problems/power-bi/desktop/connection-failed": strings.errorReportConnectionUnsupportedConnectionException,
    "https://docs.sqlbi.com/bravo/problems/power-bi/desktop/live-connection": strings.errorReportLiveConnection,
    "https://docs.sqlbi.com/bravo/problems/power-bi/desktop/not-installed": strings.errorReportNotInstalled,
    "https://docs.sqlbi.com/bravo/problems/power-bi/desktop/not-ready": strings.errorReportConnectionUnsupportedProcessNotReady,
    "https://docs.sqlbi.com/bravo/problems/power-bi/desktop/not-responding": strings.errorReportNotResponding,
    "https://docs.sqlbi.com/bravo/problems/power-bi/desktop/open-failed": strings.errorReportOpenFailed,
    "https://docs.sqlbi.com/bravo/problems/power-bi/desktop/open-timed-out": strings.errorReportOpenTimedOut,
    "https://docs.sqlbi.com/bravo/problems/power-bi/desktop/preview-failed": strings.errorReportPreviewFailed,
    "https://docs.sqlbi.com/bravo/problems/power-bi/desktop/read-failed": strings.errorReportReadFailed,
    "https://docs.sqlbi.com/bravo/problems/power-bi/desktop/report-closed": strings.errorReportClosed,
    "https://docs.sqlbi.com/bravo/problems/power-bi/desktop/update-failed": strings.errorTOMDatabaseUpdateFailed,
    "https://docs.sqlbi.com/bravo/problems/power-bi/service/access-denied": strings.errorServiceAccessDenied,
    "https://docs.sqlbi.com/bravo/problems/power-bi/service/access-expired": strings.errorServiceAccessExpired,
    "https://docs.sqlbi.com/bravo/problems/power-bi/service/account-not-deleted": strings.errorServiceAccountNotDeleted,
    "https://docs.sqlbi.com/bravo/problems/power-bi/service/account-not-saved": strings.errorServiceAccountNotSaved,
    "https://docs.sqlbi.com/bravo/problems/power-bi/service/connection-failed": strings.errorServiceConnectionFailed,
    "https://docs.sqlbi.com/bravo/problems/power-bi/service/not-connected": strings.errorServiceNotConnected,
    "https://docs.sqlbi.com/bravo/problems/power-bi/service/not-responding": strings.errorServiceNotResponding,
    "https://docs.sqlbi.com/bravo/problems/power-bi/service/operation-in-progress": strings.errorServiceOperationInProgress,
    "https://docs.sqlbi.com/bravo/problems/power-bi/service/other-organization": strings.errorServiceOtherOrganization,
    "https://docs.sqlbi.com/bravo/problems/power-bi/service/proxy-authentication-required": strings.errorServiceProxyAuthenticationRequired,
    "https://docs.sqlbi.com/bravo/problems/power-bi/service/read-failed": strings.errorServiceReadFailed,
    "https://docs.sqlbi.com/bravo/problems/power-bi/service/semantic-model-name-not-unique": strings.errorServiceSemanticModelNameNotUnique,
    "https://docs.sqlbi.com/bravo/problems/power-bi/service/semantic-model-not-found": strings.errorServiceSemanticModelNotFound,
    "https://docs.sqlbi.com/bravo/problems/power-bi/service/service-unavailable": strings.errorServiceUnavailable,
    "https://docs.sqlbi.com/bravo/problems/power-bi/service/sign-in-failed": strings.errorServiceSignInFailed,
    "https://docs.sqlbi.com/bravo/problems/power-bi/service/sign-in-timed-out": strings.errorServiceSignInTimedOut,
    "https://docs.sqlbi.com/bravo/problems/power-bi/service/sign-in-window-failed": strings.errorServiceSignInWindowFailed,
    "https://docs.sqlbi.com/bravo/problems/power-bi/service/unexpected-response": strings.errorServiceUnexpectedResponse,
    "https://docs.sqlbi.com/bravo/problems/power-bi/service/update-failed": strings.errorServiceUpdateFailed,
    "https://docs.sqlbi.com/bravo/problems/power-bi/service/xmla-disabled": strings.sceneUnsupportedReasonXmlaEndpointDisabled,
    "https://docs.sqlbi.com/bravo/problems/power-bi/service/xmla-refused": strings.sceneUnsupportedReasonXmlaEndpointRefused,
    "https://docs.sqlbi.com/bravo/problems/settings/invalid-file": strings.errorSettingsInvalidFile,
    "https://docs.sqlbi.com/bravo/problems/settings/invalid-values": strings.errorSettingsInvalidValues,
    "https://docs.sqlbi.com/bravo/problems/settings/save-failed": strings.errorUserSettingsSaveError,
    "https://docs.sqlbi.com/bravo/problems/startup/invalid-arguments": strings.errorStartupInvalidArguments,
    "https://docs.sqlbi.com/bravo/problems/startup/invalid-workspace-address": strings.errorStartupInvalidWorkspaceAddress,
    "https://docs.sqlbi.com/bravo/problems/vpax/deobfuscation-failed": strings.errorVpaxDeobfuscationError,
    "https://docs.sqlbi.com/bravo/problems/vpax/invalid-file": strings.errorVpaxFileImportError,
    "https://docs.sqlbi.com/bravo/problems/vpax/obfuscation-failed": strings.errorVpaxObfuscationError,
    "https://docs.sqlbi.com/bravo/problems/vpax/save-failed": strings.errorVpaxFileExportError,
    [accountNotFoundProblem]: strings.errorGetEnvironments,
    [dateTemplateFileNotFoundProblem]: strings.devTemplatesNotAvailable,
    [settingsReadFailedProblem]: strings.errorSettingsReadFailed,
    [signInRequiredProblem]: strings.errorNotConnected
};

export enum AppErrorType {
    Managed,
    Response,
    Abort,
    Generic
}

export class AppError {

    type: AppErrorType;
    code: number;
    message: string;
    details: string;
    traceId: string;
    exception: ExceptionDetails;
    // The type of the problem that the API reported, if any.
    problemType?: string;
    readonly requestAborted: boolean;
    readonly requestTimedout: boolean;

    private constructor(type: AppErrorType, message?: string, code?: number, traceId?: string, details?: string, exception?: ExceptionDetails) {
        if (!message)
            message = i18n(strings.errorUnspecified);

        this.message = message;
        this.details = details;

        this.type = type;
        this.code = code;
        this.requestAborted = (type == AppErrorType.Abort && code == Utils.ResponseStatusCode.Aborted);
        this.requestTimedout = (type == AppErrorType.Abort && code == Utils.ResponseStatusCode.Timeout);

        this.traceId = traceId;
        this.exception = exception;
    }

    // Undefined for a problem that comes inside a successful response, which has no code.
    get codeText(): string | undefined {
        return this.code ? `${this.type != AppErrorType.Managed ? "HTTP/" : ""}${this.code}` : undefined;
    }

    // Callers that put the text into HTML leave out the exception: its stack trace has characters such as < and >.
    toString(anonymize = false, includeTraceId = true, includeVersion = true, includeException = false) {

        const text = (value: string) => (anonymize ? Utils.Obj.anonymize(value, pii) : value);

        let lines = [`${ i18n(strings.error) }${ this.codeText ? ` ${this.codeText}` : "" }: ${ text(this.message) }`];
        if (this.details)
            lines.push(text(this.details));
        if (includeTraceId && this.traceId)
            lines.push(`${ i18n(strings.traceId) }: ${this.traceId}`);
        if (includeVersion && app)
            lines.push(`${i18n(strings.version)}: ${app.currentVersion.toString()}`);
        if (includeException && this.exception)
            lines.push(text(this.exception.stackTrace));

        return lines.join("\n");
    }

    static InitFromProblem(problem: ProblemDetails, message?: string) {

        let errorType;
        let errorMessage;
        let errorDetails;

        // Not authorized: the page doesn't have the host's API key. This never asks for a Power BI sign-in.
        if (problem.status == Utils.ResponseStatusCode.NotAuthorized) {
            errorType = AppErrorType.Response;
            errorMessage = i18n(strings.errorPageNotConnected);

        // A feature's problem: its message, with the technical message of its cause as the details
        } else if (problem.type in problemMessages) {
            errorType = AppErrorType.Response;
            errorMessage = i18n(problemMessages[problem.type]);
            errorDetails = problem.detail;

        // A file over the host's limit
        } else if (problem.status == Utils.ResponseStatusCode.ContentTooLarge) {
            errorType = AppErrorType.Response;
            // No decimals: "100 MB" rather than "100.00 MB".
            const limit = Utils.Format.bytes(Host.MAX_FILE_SIZE, I18n.instance.locale.locale, 0);
            errorMessage = i18n(strings.errorFileTooLarge, { limit });

        // Aborted
        } else if (problem.status == Utils.ResponseStatusCode.Aborted) {
            errorType = AppErrorType.Abort;
            errorMessage = i18n(strings.errorAborted);

        // Timeout
        } else if (problem.status == Utils.ResponseStatusCode.Timeout) {
            errorType = AppErrorType.Abort;
            errorMessage = i18n(strings.errorTimeout);

        // HTTP error (unhandled)
        } else {
            errorType = AppErrorType.Response;
            errorMessage = problem.title ? problem.title : i18n(strings.errorUnspecified);
            if (errorMessage.trim().slice(-1) != ".") errorMessage += ".";

            errorDetails = problem.detail;
        }

        if (message) errorMessage = message;

        const error = new AppError(errorType, errorMessage, problem.status, problem.traceId, errorDetails, problem.exception);
        error.problemType = problem.type;
        return error;
    }

    static InitFromProblemCode(code: AppProblem, message?: string, details?: string) {
        if (!message) message = i18n((<any>strings)[`error${AppProblem[code]}`]);

        return new AppError(AppErrorType.Managed, message, code, undefined, details);
    }

    //This error is not generated by the host, so it should be tracked if >= 500
    static InitFromResponseStatus(code: number, message?: string, track = true) {

        let problem: ProblemDetails = { status: code };
        if (message) problem.title = message;

        if (track && code >= 500 && telemetry.enabled) {
            problem.traceId = Utils.Text.uuid();
            telemetry.trackError(problem);
        }
        return AppError.InitFromProblem(problem, message);
    }

    static InitFromError(error: Error){
        return AppError.InitFromProblem({ status: Utils.ResponseStatusCode.InternalError, title: error.message });
    }

    static InitFromString(message: string){
        return AppError.InitFromProblem({ status: Utils.ResponseStatusCode.InternalError, title: message });
    }
}
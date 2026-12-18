/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { ExceptionDetails, Host, ProblemDetails } from '../controllers/host';
import { Dic, Utils } from '../helpers/utils';
import { app, logger, telemetry } from '../main';
import { I18n, i18nText } from '../model/i18n';
import { pii } from './pii';
import { strings } from './strings';

// The errors that the page raises itself. The API identifies its own errors by the type of their problem details.
export enum AppProblem {
    TOMDatabaseUpdateErrorMeasure = 104,
    ConnectionUnsupported = 200,
    ExportDataFileError = 700
}

// The localized message for each type of problem that the API reports.
const problemMessages: Dic<strings> = {
    "https://docs.sqlbi.com/bravo/problems/analyze-model/invalid-vpax-file": strings.errorVpaxFileImportError
};

export enum AppErrorType {
    Managed,
    Response,
    Abort,
    Auth,
    Generic
}

export class AppError {

    type: AppErrorType;
    code: number;
    message: string;
    details: string;
    traceId: string;
    exception: ExceptionDetails;
    readonly requestAborted: boolean;
    readonly requestTimedout: boolean;

    private constructor(type: AppErrorType, message?: string, code?: number, traceId?: string, details?: string, exception?: ExceptionDetails) {
        if (!message)
            message = i18nText(strings.errorUnspecified);

        this.message = message;
        this.details = details;

        this.type = type;
        this.code = code;
        this.requestAborted = (type == AppErrorType.Abort && code == Utils.ResponseStatusCode.Aborted);
        this.requestTimedout = (type == AppErrorType.Abort && code == Utils.ResponseStatusCode.Timeout);

        this.traceId = traceId;
        this.exception = exception;
    }

    // The stack trace is long, so only the text that "Copy Error" copies includes it.
    toString(anonymize = false, includeTraceId = true, includeVersion = true, includeException = false) {

        const text = (value: string) => (anonymize ? Utils.Obj.anonymize(value, pii) : value);

        let lines = [`${ i18nText(strings.error) }${ this.code ? ` ${this.type != AppErrorType.Managed ? "HTTP/" : "" }${ this.code }` : "" }: ${ text(this.message) }`];
        if (this.details)
            lines.push(text(this.details));
        if (includeTraceId && this.traceId)
            lines.push(`${ i18nText(strings.traceId) }: ${this.traceId}`);
        if (includeVersion && app)
            lines.push(`${i18nText(strings.version)}: ${app.currentVersion.toString()}`);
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
            errorMessage = i18nText(strings.errorPageNotConnected);

        // A feature's problem: its message, with the technical message of its cause as the details
        } else if (problem.type in problemMessages) {
            errorType = AppErrorType.Response;
            errorMessage = i18nText(problemMessages[problem.type]);
            errorDetails = problem.detail;

        // A file over the host's limit
        } else if (problem.status == Utils.ResponseStatusCode.ContentTooLarge) {
            errorType = AppErrorType.Response;
            // No decimals: "100 MB" rather than "100.00 MB".
            const limit = Utils.Format.bytes(Host.MAX_VPAX_FILE_SIZE, I18n.instance.locale.locale, 0);
            errorMessage = i18nText(strings.errorFileTooLarge, { limit });

        // Aborted
        } else if (problem.status == Utils.ResponseStatusCode.Aborted) {
            errorType = AppErrorType.Abort;
            errorMessage = i18nText(strings.errorAborted);

        // Timeout
        } else if (problem.status == Utils.ResponseStatusCode.Timeout) {
            errorType = AppErrorType.Abort;
            errorMessage = i18nText(strings.errorTimeout);

        // HTTP error (unhandled)
        } else {
            errorType = AppErrorType.Response;
            errorMessage = problem.title ? problem.title : i18nText(strings.errorUnspecified);
            if (errorMessage.trim().slice(-1) != ".") errorMessage += ".";

            errorDetails = problem.detail;
        }

        if (message) errorMessage = message;

        return new AppError(errorType, errorMessage, problem.status, problem.traceId, errorDetails, problem.exception);
    }

    static InitFromProblemCode(code: AppProblem, message?: string, details?: string) {
        if (!message) message = i18nText((<any>strings)[`error${AppProblem[code]}`]);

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
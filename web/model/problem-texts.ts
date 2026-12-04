/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { ProblemCode } from '../generated/bravo';
import { strings } from './strings';

/**
 * The string shown to the user for each problem code of the host API. ProblemCode is the type that the generated
 * client has for the closed set of codes. Because the table is a Record<ProblemCode, strings>, the type check
 * fails when the host adds a code that has no entry here.
 */
export const problemTexts: Record<ProblemCode, strings> = {
    InvalidRequest: strings.errorUnhandled,
    ValidationFailed: strings.errorUnhandled,
    Unauthorized: strings.errorNotAuthorized,
    NotFound: strings.errorNotFound,
    MethodNotAllowed: strings.errorUnhandled,
    UnsupportedMediaType: strings.errorUnhandled,
    Unexpected: strings.errorUnhandled,
    HttpError: strings.errorUnspecified,
    UpdateCheckFailed: strings.errorCheckForUpdates,
    UpdateCheckDisabled: strings.optionPolicyNotice,
    SettingsSaveFailed: strings.errorUserSettingsSaveError,
    ProxyAuthenticationRequired: strings.errorProxyAuthenticationRequired,
    ProxyConnectionRefused: strings.errorProxyConnectionRefused,
    ServerUnreachable: strings.errorServerUnreachable,
    SecureConnectionFailed: strings.errorSecureConnectionFailed,
    ProxyCredentialsStoreFailed: strings.errorProxyCredentialsStoreFailed,
    DesktopReportsListFailed: strings.errorDesktopReportsListFailed,
    ModelServerNotAllowed: strings.errorConnectionUnsupported,
    ModelConnectionFailed: strings.errorAnalysisServicesConnectionFailed,
    ModelDatabaseNotFound: strings.errorTOMDatabaseDatabaseNotFound,
    DesktopReportOpenFailed: strings.errorDesktopReportOpenFailed,
    DesktopReportOpenTimedOut: strings.errorDesktopReportOpenTimedOut,
    SignInRequired: strings.errorNotConnected,
    SignInFailed: strings.errorSignInMsalExceptionOccurred,
    SignInTimedOut: strings.errorSignInTimedOut,
    SignInInProgress: strings.errorSignInInProgress,
    ServiceRequestFailed: strings.errorServiceRequestFailed,
    SemanticModelNotFound: strings.errorDatasetNotFound,
    SemanticModelConnectionNotSupported: strings.errorConnectionUnsupported
};

/**
 * Returns the string for the code of an error response. A response has no code, or a code that is not in the
 * table, only when something other than the host of this web UI sent it: it gets the string of an unspecified
 * error.
 */
export function problemText(code: string | null | undefined): strings {
    return (isProblemCode(code) ? problemTexts[code] : strings.errorUnspecified);
}

export function isProblemCode(code: string | null | undefined): code is ProblemCode {
    return (typeof code === "string" && Object.prototype.hasOwnProperty.call(problemTexts, code));
}

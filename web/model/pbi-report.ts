/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { ProblemDetails } from '../controllers/host';
import { ASCompatibilityMode } from './tabular'

export interface PBIDesktopReport {
    reportName: string
    serverName: string
    databaseName?: string
    compatibilityMode?: ASCompatibilityMode

    // Why Bravo can't use the report, which then has no database.
    problem?: ProblemDetails
}

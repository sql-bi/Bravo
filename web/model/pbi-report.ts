/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { DesktopReportDetails } from '../generated/bravo';
import { ASCompatibilityMode } from './tabular'

/**
 * A report of Power BI Desktop as the web UI keeps it for a document. It is a report of the list of the host,
 * GET /power-bi/desktop/reports, or the report that an activation asks for. The list has no database yet,
 * and an activation knows no process: `databaseName` comes from the command line of an activation, and `id`
 * from the list.
 */
export interface PBIDesktopReport extends Omit<DesktopReportDetails, "id"> {
    id?: number
    databaseName?: string
    compatibilityMode?: ASCompatibilityMode
}

/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { DesktopReportDetails } from '../generated/bravo';
import { ASCompatibilityMode } from './tabular'

/**
 * A report of Power BI Desktop in a document: an item of GET /power-bi/desktop/reports, or the report of an
 * activation. `id` comes from the list only, `databaseName` from the --database argument of an activation only.
 */
export interface PBIDesktopReport extends Omit<DesktopReportDetails, "id"> {
    id?: number
    databaseName?: string
    compatibilityMode?: ASCompatibilityMode
}

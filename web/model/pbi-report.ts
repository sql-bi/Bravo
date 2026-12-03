/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { DesktopReportDetails } from '../generated/bravo';
import { ASCompatibilityMode } from './tabular'

/**
 * A report of Power BI Desktop in a document: an item of GET /power-bi/desktop/reports, or the report of an
 * activation whose server no item of the list has, such as the remote server of a report with a live
 * connection. `id` comes from the list only. `serverName` and `databaseName` together identify the document
 * (Doc.getId).
 */
export interface PBIDesktopReport extends Omit<DesktopReportDetails, "id"> {
    id?: number
    compatibilityMode?: ASCompatibilityMode
}

/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { DesktopReportDetails } from '../generated/bravo';
import { ASCompatibilityMode } from './tabular'

/**
 * A Power BI Desktop report in a document: an item from GET /power-bi/desktop/reports, or the report from an
 * activation whose server isn't in any list item, such as the remote server of a report with a live connection.
 * `id` comes only from the list. `serverName` and `databaseName` together identify the document, or `id` when
 * there's no server (Doc.getId).
 */
export interface PBIDesktopReport extends Omit<DesktopReportDetails, "id"> {
    id?: number
    compatibilityMode?: ASCompatibilityMode
}

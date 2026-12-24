/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { ASCompatibilityMode } from './tabular'

export interface PBIDesktopReport {
    id: string
    name: string
    isLoading: boolean
    compatibilityMode?: ASCompatibilityMode
}

/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

export interface PBIDesktopReport {
    id: string
    name: string
    isLoading: boolean
    hasLiveConnection: boolean // The model is on a server instead of in Power BI Desktop
}

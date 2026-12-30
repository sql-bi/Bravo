/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

export type DatasetEndorsement = "none" | "promoted" | "certified";

// Whether the user can read the definition of a dataset and, if not, why.
export type DatasetMetadataAccess = "granted" | "xmlaNotSupported" | "xmlaDisabled" | "writePermissionRequired" | "xmlaRefused";

// A dataset that the user can see in the Power BI service.
export interface PBIDataset {
    id: string
    name: string
    workspaceName?: string
    owner?: string
    endorsement: DatasetEndorsement
    isOnPremises: boolean // An Analysis Services server hosts the model
}

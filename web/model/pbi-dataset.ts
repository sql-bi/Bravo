/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

export type DatasetEndorsement = "none" | "promoted" | "certified";

// Whether the user can read the definition of a dataset and, if not, why.
export type DatasetMetadataAccess = "granted" | "xmlaNotSupported" | "xmlaDisabled" | "writePermissionRequired" | "xmlaRefused";

// Whether the user can read the definition of a dataset or of a model on a server and, if not, why.
export type MetadataAccess = DatasetMetadataAccess | "administratorPermissionRequired";

// The name of a dataset, for when Power BI Desktop doesn't pass the ID.
export interface PBIDatasetName {
    organization: string
    workspaceName: string
    name: string
}

// What identifies a dataset: its ID or, until Bravo has found the dataset, its name.
export type PBIDatasetReference = Pick<PBIDataset, "id"> | PBIDatasetName;

// A dataset that the user can see in the Power BI service.
export interface PBIDataset {
    id: string
    name: string
    workspaceName?: string
    owner?: string
    endorsement: DatasetEndorsement
    isExternallyHosted: boolean // An Analysis Services server hosts the model
}

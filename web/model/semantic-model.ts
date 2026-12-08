/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { SemanticModelDetails } from '../generated/bravo';

/**
 * A Power BI semantic model as the source of a document: an item from GET /power-bi/service/semantic-models, or a
 * placeholder with only an ID and an empty name for a model that an activation specified and the list doesn't
 * contain. `id` identifies the document (Doc.getId). Requests identify a model only by ID, and the host looks up
 * everything else in its own list.
 */
export type SemanticModel = SemanticModelDetails;

/** Returns the model with `id` from `models`. Model IDs are compared case-insensitively. */
export function findSemanticModel(models: SemanticModel[], id: string): SemanticModel | undefined {
    const lowerCaseId = id.toLowerCase();

    return models.find(model => model.id.toLowerCase() == lowerCaseId);
}

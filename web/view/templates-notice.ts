/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { ProblemDetails } from '../controllers/host';
import { AppError } from '../model/exceptions';
import { i18n } from '../model/i18n';
import { strings } from '../model/strings';

export interface TemplatesState {
    isComplete: boolean
    organizationProblem?: ProblemDetails
}

// Tells the user why a list of templates may lack some of them. Hides the element if there's nothing to say.
export function showTemplatesNotice(element: HTMLElement, state: TemplatesState) {
    const problem = state.organizationProblem;
    const text = (problem ? AppError.InitFromProblem(problem).message : (state.isComplete ? "" : i18n(strings.devTemplatesLoading)));

    element.textContent = text;
    element.title = problem?.detail ?? "";
    element.toggle(!!text);
}
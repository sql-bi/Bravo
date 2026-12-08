/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import type { AppError } from '../model/exceptions';

/** Returns the error that `call` rejects with, and fails the test if `call` resolves instead. */
export function failureOf<T = AppError>(call: Promise<unknown>): Promise<T> {
    return call.then(() => { throw new Error("The call did not fail."); }, error => error);
}

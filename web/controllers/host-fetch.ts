/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import type { ProblemDetails } from '../generated/bravo';

/** The base URL of the host API, without a trailing slash, and the bearer token that every request must carry. */
export interface HostConnection {
    address: string
    token: string
}

/** An error response of the host API: the HTTP status and the problem details of the body, if the body is JSON. */
export class HostProblem extends Error {

    constructor(readonly status: number, readonly problem?: ProblemDetails) {
        super(problem?.title ?? `HTTP ${status}`);
        this.name = "HostProblem";
    }
}

let connection: HostConnection = { address: "", token: "" };

/** Sets the connection that hostFetch uses for every request of the generated client. */
export function connectHost(hostConnection: HostConnection) {
    connection = hostConnection;
}

/**
 * The mutator of the generated client (orval.config.mjs): every generated function sends its request through
 * this function. It prepends the base URL of the host API, adds the bearer token, and passes on the other
 * options of the caller, such as the AbortSignal that cancels the request. It throws a HostProblem for a
 * response whose status is not in the range 200-299.
 */
export async function hostFetch<T>(url: string, options: RequestInit): Promise<T> {

    const headers = new Headers(options.headers);
    headers.set("Authorization", `Bearer ${connection.token}`);

    const response = await fetch(`${connection.address}${url}`, { ...options, headers });
    if (!response.ok)
        throw new HostProblem(response.status, await readProblem(response));

    // A response without a body, such as one with status 204, has no JSON to parse
    const text = await response.text();
    return <T>(text ? JSON.parse(text) : undefined);
}

async function readProblem(response: Response): Promise<ProblemDetails | undefined> {
    try {
        return await response.json();
    } catch (ignore) {
        return undefined;
    }
}

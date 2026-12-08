/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import type { ProblemDetails } from '../generated/bravo';

/** The host API base URL, without a trailing slash, and the bearer token that every request must include. */
export interface HostConnection {
    address: string
    token: string
}

/** An error response from the host API: the HTTP status and, if the body is JSON, the problem details it holds. */
export class HostProblem extends Error {

    constructor(readonly status: number, readonly problem?: ProblemDetails) {
        super(problem?.title ?? `HTTP ${status}`);
        this.name = "HostProblem";
    }
}

let connection: HostConnection = { address: "", token: "" };

/** Sets the connection that hostFetch uses for every request from the generated client. */
export function connectHost(hostConnection: HostConnection) {
    connection = hostConnection;
}

/**
 * The mutator for the generated client (orval.config.mjs). Every generated function sends its request through
 * this function, which prepends the host API base URL, adds the bearer token, and passes on the caller's other
 * options, such as the AbortSignal that cancels the request. Throws a HostProblem for a response whose status
 * is outside the 200-299 range.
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

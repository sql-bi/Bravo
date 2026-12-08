/*!
 * Bravo for Power BI
 * Copyright (c) SQLBI corp. - All rights reserved.
 * https://www.sqlbi.com
*/

import { describe, expect, it } from 'vitest';
import { ProblemCode } from '../../generated/bravo';
import en from '../../model/i18n/en';
import { isProblemCode, problemText, problemTexts } from '../../model/problem-texts';
import { strings } from '../../model/strings';

describe("error code texts", () => {

    // The type of problemTexts, Record<ProblemCode, strings>, makes the type checker enforce the same rule. This
    // test checks it at run time against the values of the generated ProblemCode object.
    it("exist for every code in the contract and for no other", () => {
        expect(Object.keys(problemTexts).sort()).toEqual(Object.values(ProblemCode).sort());
    });

    it.each(Object.values(ProblemCode))("include English text for %s", code => {
        const text = en.strings[problemText(code)];

        expect(text).toBeTruthy();
    });

    it("tell a missing token apart from a route that does not exist", () => {
        expect(problemText("Unauthorized")).toBe(strings.errorNotAuthorized);
        expect(problemText("NotFound")).toBe(strings.errorNotFound);
    });

    it.each([
        ["a code of a host of another version", "ModelChangedInAnotherVersion"],
        ["a code in another case", "notfound"],
        ["an empty code", ""],
        ["no code", undefined],
        ["null", null],
        ["the name of a member of every object", "toString"],
        ["the name of the prototype", "__proto__"],
    ])("fall back to the unspecified error text for %s", (_, code) => {
        expect(isProblemCode(code)).toBe(false);
        expect(problemText(code)).toBe(strings.errorUnspecified);
    });
});

using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Bravo.Architecture.Tests;

internal static class RuleAssert
{
    // Assert.Empty truncates each item to fifty characters, and the text of a violation must be readable in full.
    public static void NoViolations(IEnumerable<string> violations)
    {
        var lines = violations.ToList();
        if (lines.Count > 0)
        {
            Assert.Fail(string.Join(Environment.NewLine, lines));
        }
    }
}

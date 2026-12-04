using System;
using System.Linq;
using Bravo.Api.Problems;
using Xunit;

namespace Bravo.Api.Tests.Problems;

public sealed class ProblemCodesTests
{
    // A name that appeared in both ApiProblemCode and ErrorCode would have two meanings for the web UI.
    [Fact]
    public void All_ApiAndUseCaseCodes_ShareNoName()
    {
        var names = ProblemCodes.All;

        Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
    }
}

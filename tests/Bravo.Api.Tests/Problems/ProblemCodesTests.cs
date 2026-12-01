using System;
using System.Linq;
using Bravo.Api.Problems;
using Xunit;

namespace Bravo.Api.Tests.Problems;

public sealed class ProblemCodesTests
{
    // A code name used by both the API and a use case would have two meanings for the web UI.
    [Fact]
    public void All_TheCodesOfTheApiAndOfTheUseCases_ShareNoName()
    {
        var names = ProblemCodes.All;

        Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
    }
}

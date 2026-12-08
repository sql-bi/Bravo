using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace Bravo.Architecture.Tests;

/// <summary>
/// The projects in <c>src/</c>, each with the projects it's allowed to reference. A project that isn't listed
/// here fails the tests.
/// </summary>
internal static class ProductionProjects
{
    public static FrozenDictionary<string, ImmutableArray<string>> AllowedReferences { get; } =
        new Dictionary<string, ImmutableArray<string>>
        {
            ["Bravo.Core"] = [],
            ["Bravo.Api"] = ["Bravo.Core"],
            ["Bravo.Platform.Windows"] = ["Bravo.Core"],
            ["Bravo.Desktop"] = ["Bravo.Api", "Bravo.Core", "Bravo.Platform.Windows"],
            ["Bravo.Setup"] = [],
        }.ToFrozenDictionary(StringComparer.Ordinal);
}

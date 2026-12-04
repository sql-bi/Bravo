using System;

namespace Bravo.Architecture.Tests;

internal static class CompilerGeneratedTypes
{
    // The C# compiler gives closures, state machines, and similar types a name that contains '<', which can't
    // appear in source code.
    public static bool Contains(Type type)
    {
        for (var current = type; current is not null; current = current.DeclaringType)
        {
            if (current.Name.Contains('<', StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}

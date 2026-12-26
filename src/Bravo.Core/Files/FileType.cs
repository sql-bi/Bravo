using System;
using System.IO;

namespace Bravo.Core.Files;

internal sealed record FileType(string Name, string Extension)
{
    public static FileType Pbix { get; } = new("PBIX", ".pbix");

    public bool Matches(string path)
    {
        return string.Equals(Path.GetExtension(path), Extension, StringComparison.OrdinalIgnoreCase);
    }
}

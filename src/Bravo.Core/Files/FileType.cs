using System;

namespace Bravo.Core.Files;

internal sealed record FileType(string Name, string Extension)
{
    public static FileType CodeWorkspace { get; } = new("Visual Studio Code workspace", ".code-workspace");

    public static FileType DateTemplatePackage { get; } = new("Bravo template", ".package.json");

    public static FileType ObfuscatedVpax { get; } = new("Obfuscated VPAX", ".ovpax");

    public static FileType Pbix { get; } = new("PBIX", ".pbix");

    public static FileType Vpax { get; } = new("VPAX", ".vpax");

    public static FileType Xlsx { get; } = new("XLSX", ".xlsx");

    /// <summary>
    /// Adds the extension to a path that doesn't have it. Any other extension stays, because it can be part of the
    /// name, as in "Sales.2024".
    /// </summary>
    public string AddExtension(string path)
    {
        return Matches(path) ? path : path + Extension;
    }

    public bool Matches(string path)
    {
        // Path.GetExtension returns only ".json" for a template package.
        return path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);
    }
}

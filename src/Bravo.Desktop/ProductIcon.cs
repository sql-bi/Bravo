using System;
using System.Drawing;

namespace Bravo.Desktop;

/// <summary>
/// Provides the application icon in all its sizes, loaded from the assembly resources.
/// </summary>
internal static class ProductIcon
{
    private const string ResourceName = "Bravo.ico";

    public static Icon Load()
    {
        using var stream = typeof(ProductIcon).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The assembly has no resource named {ResourceName}.");
        return new Icon(stream);
    }
}

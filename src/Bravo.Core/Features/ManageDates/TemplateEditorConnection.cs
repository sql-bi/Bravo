using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Represents the address and the key that the Visual Studio Code extension uses to call Bravo. The extension reads
/// them from a file in the workspace, so never change the name of the file or of the properties.
/// </summary>
internal sealed record TemplateEditorConnection(string Address, string Token)
{
    // The length is in hexadecimal digits, so the key has 128 random bits.
    private const int TokenLength = 32;

    /// <summary>
    /// Creates a connection with a new random key.
    /// </summary>
    public static TemplateEditorConnection Create(string address)
    {
        return new TemplateEditorConnection(address, RandomNumberGenerator.GetHexString(TokenLength, lowercase: true));
    }

    public void Save(string workspaceFolder)
    {
        var path = Path.Combine(workspaceFolder, "bravo-config.json");
        File.WriteAllText(path, JsonSerializer.Serialize(this, JsonSerializerOptions.Web));
    }
}

using System.Text.Json;
using Xunit;

namespace Bravo.Api.Tests;

internal static class JsonAssert
{
    /// <summary>
    /// Verifies that a JSON value equals the specified JSON text, regardless of white space and of the order of
    /// object members.
    /// </summary>
    public static void Equal(string expected, JsonElement actual)
    {
        using var expectedDocument = JsonDocument.Parse(expected);
        Assert.True(
            JsonElement.DeepEquals(expectedDocument.RootElement, actual),
            $"Expected: {expectedDocument.RootElement.GetRawText()}\nActual: {actual.GetRawText()}");
    }
}

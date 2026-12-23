using System.Text.Json;
using System.Text.Json.Nodes;
using Bravo.Core.Json;
using Xunit;

namespace Bravo.Core.Tests.Json;

public sealed class LenientJsonDeserializerTests
{
    [Fact]
    public void Deserialize_KeepsInitialValuesOnlyForInvalidMembers()
    {
        var members = new JsonObject
        {
            ["Width"] = "wide",
            ["Height"] = 20,
            ["Title"] = null,
        };

        var (window, errors) = LenientJsonDeserializer.Deserialize<Window>(members, JsonSerializerOptions.Default);

        Assert.Equal(new Window(Height: 20, Title: null), window);
        var error = Assert.Single(errors);
        Assert.Equal("Width", error.Name);
        Assert.Equal("$.Width", error.Exception.Path);
    }

    [Fact]
    public void Deserialize_LeavesMembersUnchanged()
    {
        var members = new JsonObject
        {
            ["Width"] = "wide",
            ["Unknown"] = true,
        };

        LenientJsonDeserializer.Deserialize<Window>(members, JsonSerializerOptions.Default);

        Assert.Equal(2, members.Count);
    }

    private sealed record Window(int Width = 800, int Height = 600, string? Title = "Bravo");
}

using System.Text.Json;
using Bravo.Tests.Shared;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Bravo.Host.Tests;

public sealed class JsonOptionsTests
{
    [Fact]
    public void Serialize_WritesCamelCaseNamesAndEnumsAndOmitsNulls()
    {
        var options = GetSerializerOptions();

        var json = JsonSerializer.Serialize(new Sample("a", SampleKind.SecondValue, 1), options);

        Assert.Equal("""{"name":"a","kind":"secondValue","size":1}""", json);
    }

    [Fact]
    public void Deserialize_ReadsValidJson()
    {
        var options = GetSerializerOptions();

        var sample = JsonSerializer.Deserialize<Sample>(
            """{"name":"a","kind":"secondValue","size":1,"note":"b"}""",
            options);

        Assert.Equal(new Sample("a", SampleKind.SecondValue, 1, "b"), sample);
    }

    [Theory]
    [InlineData("""{"name":"a","kind":"secondValue","size":1,"color":"red"}""")]
    [InlineData("""{"name":"a","name":"b","kind":"secondValue","size":1}""")]
    [InlineData("""{"Name":"a","kind":"secondValue","size":1}""")]
    [InlineData("""{"name":null,"kind":"secondValue","size":1}""")]
    [InlineData("""{"kind":"secondValue","size":1}""")]
    [InlineData("""{"name":"a","kind":1,"size":1}""")]
    [InlineData("""{"name":"a","kind":"secondValue","size":"1"}""")]
    public void Deserialize_RejectsJsonThatBreaksStrictRules(string json)
    {
        var options = GetSerializerOptions();

        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Sample>(json, options));
    }

    private static JsonSerializerOptions GetSerializerOptions()
    {
        using var host = new BravoHostBuilder(TestHostOptions.Create()).Build();
        return host.Services.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;
    }

    private sealed record Sample(string Name, SampleKind Kind, int Size, string? Note = null);

    private enum SampleKind
    {
        FirstValue,
        SecondValue,
    }
}

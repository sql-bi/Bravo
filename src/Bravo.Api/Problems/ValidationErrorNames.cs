using System.Linq;
using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace Bravo.Api.Problems;

/// <summary>
/// Converts the keys in the <c>errors</c> member of a validation problem to JSON property names.
/// </summary>
/// <remarks>
/// Validation identifies an invalid value by its .NET property path, such as <c>Proxy.Address</c>, but a
/// client knows the value by its JSON path, <c>proxy.address</c>.
/// </remarks>
internal static class ValidationErrorNames
{
    public static void UseJsonNames(HttpValidationProblemDetails problem, JsonNamingPolicy? namingPolicy)
    {
        if (namingPolicy is null)
        {
            return;
        }

        var errors = problem.Errors.ToArray();
        problem.Errors.Clear();
        foreach (var (name, messages) in errors)
        {
            problem.Errors[ToJsonName(name, namingPolicy)] = messages;
        }
    }

    private static string ToJsonName(string name, JsonNamingPolicy namingPolicy)
    {
        // Each dot-separated segment is a property name, optionally followed by a collection index.
        return string.Join('.', name.Split('.').Select(namingPolicy.ConvertName));
    }
}

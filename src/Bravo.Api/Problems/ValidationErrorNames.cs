using System.Linq;
using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace Bravo.Api.Problems;

/// <summary>
/// Renames the keys of the <c>errors</c> member of a validation problem to JSON property names.
/// </summary>
/// <remarks>
/// Validation names an invalid value by its .NET property path, such as <c>Proxy.Address</c>. A client knows the
/// value by its JSON path, <c>proxy.address</c>.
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
        // The key is a property path: each segment between dots is a property name, which the index of a
        // collection item can follow.
        return string.Join('.', name.Split('.').Select(namingPolicy.ConvertName));
    }
}

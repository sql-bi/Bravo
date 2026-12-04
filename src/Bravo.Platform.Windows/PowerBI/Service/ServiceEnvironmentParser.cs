using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Text.Json;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Service;

namespace Bravo.Platform.Windows.PowerBI.Service;

// The Power BI service doesn't document this response. The members read here are the ones that 1.0.x reads.
/// <summary>
/// Parses the Power BI service's response to a discovery request: a JSON object whose <c>environments</c> array
/// lists, for each cloud, its <c>cloudName</c>, <c>services</c>, and <c>clients</c>.
/// </summary>
internal static class ServiceEnvironmentParser
{
    // Clouds that Microsoft uses to develop and test the service. The response also lists them for a Microsoft
    // account, but no user of the application signs in to them.
    private static readonly FrozenSet<string> s_internalClouds =
        FrozenSet.ToFrozenSet(["OneBox", "DAILY", "Int3", "PpeCloud", "DXT"], StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Returns the environments in <paramref name="root"/>.
    /// </summary>
    /// <remarks>
    /// An environment without the Microsoft Entra ID service, the Power BI service, or the Power BI Desktop
    /// client is skipped, because an account can't sign in to it.
    /// </remarks>
    /// <exception cref="BravoException">
    /// <see cref="ErrorCode.ServiceRequestFailed"/>: <paramref name="root"/> has no <c>environments</c> array.
    /// </exception>
    public static List<ServiceEnvironment> Parse(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("environments", out var items)
            || items.ValueKind != JsonValueKind.Array)
        {
            throw new BravoException(ErrorCode.ServiceRequestFailed, "The Power BI service returned no list of environments.");
        }

        var environments = new List<ServiceEnvironment>();
        foreach (var item in items.EnumerateArray())
        {
            if (TryParseEnvironment(item) is { } environment)
            {
                environments.Add(environment);
            }
        }

        return environments;
    }

    private static ServiceEnvironment? TryParseEnvironment(JsonElement item)
    {
        if (ServiceRequest.GetString(item, "cloudName") is not { Length: > 0 } name || s_internalClouds.Contains(name))
        {
            return null;
        }

        var entra = FindByName(item, "services", "aad");
        var service = FindByName(item, "services", "powerbi-backend");

        // Sign in with the Power BI Desktop app registration, as 1.0.x does. It already has the permissions on
        // the Power BI service and needs no administrator consent in each tenant.
        var client = FindByName(item, "clients", "powerbi-desktop");

        var authority = ServiceRequest.ParseHttpsUri(ServiceRequest.GetString(entra, "endpoint"));
        var serviceAddress = ServiceRequest.ParseHttpsUri(ServiceRequest.GetString(service, "endpoint"));
        var resource = ServiceRequest.GetString(service, "resourceId");
        var clientId = ServiceRequest.GetString(client, "appId");
        if (authority is null || serviceAddress is null || string.IsNullOrEmpty(resource) || string.IsNullOrEmpty(clientId))
        {
            return null;
        }

        return new ServiceEnvironment
        {
            Name = name,
            Description = GetDescription(name),
            Authority = authority,
            ClientId = clientId,
            Resource = resource,
            ServiceAddress = serviceAddress,
        };
    }

    /// <summary>
    /// Returns the item of the <paramref name="arrayName"/> array whose <c>name</c> is <paramref name="name"/>,
    /// or an undefined element.
    /// </summary>
    private static JsonElement FindByName(JsonElement environment, string arrayName, string name)
    {
        if (!environment.TryGetProperty(arrayName, out var array) || array.ValueKind != JsonValueKind.Array)
        {
            return default;
        }

        foreach (var item in array.EnumerateArray())
        {
            if (string.Equals(ServiceRequest.GetString(item, "name"), name, StringComparison.OrdinalIgnoreCase))
            {
                return item;
            }
        }

        return default;
    }

    private static string GetDescription(string cloudName)
    {
        // The texts that 1.0.x shows when an account has more than one environment. An unknown cloud is shown
        // under the name that the service returns.
        return cloudName.ToUpperInvariant() switch
        {
            "GLOBALCLOUD" => "Power BI",
            "CHINACLOUD" => "Power BI China (operated by 21Vianet)",
            "USGOVCLOUD" => "Power BI for US Government",
            "USGOVDODL4CLOUD" => "Power BI for US Government (L4)",
            "USGOVDODL5CLOUD" => "Power BI for US Government (L5)",
            _ => cloudName,
        };
    }
}

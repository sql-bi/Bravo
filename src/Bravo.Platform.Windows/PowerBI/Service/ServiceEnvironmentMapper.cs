using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Service;
using Bravo.Platform.Windows.PowerBI.Service.Contracts;

namespace Bravo.Platform.Windows.PowerBI.Service;

/// <summary>
/// Builds the environments that an account can sign in to from the Power BI service's discovery response.
/// </summary>
internal static class ServiceEnvironmentMapper
{
    // Clouds that Microsoft uses to develop and test the service. The response also lists them for a Microsoft
    // account, but no user of the application signs in to them.
    private static readonly FrozenSet<string> s_internalClouds =
        FrozenSet.ToFrozenSet(["OneBox", "DAILY", "Int3", "PpeCloud", "DXT"], StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Returns the environments in <paramref name="response"/>.
    /// </summary>
    /// <remarks>
    /// An environment without the Microsoft Entra ID service, the Power BI service, or the Power BI Desktop
    /// client is skipped, because an account can't sign in to it.
    /// </remarks>
    /// <exception cref="BravoException">
    /// <see cref="ErrorCode.ServiceRequestFailed"/>: <paramref name="response"/> has no list of environments.
    /// </exception>
    public static List<ServiceEnvironment> Map(DiscoveryResponse? response)
    {
        if (response?.Environments is not { } clouds)
        {
            throw new BravoException(ErrorCode.ServiceRequestFailed, "The Power BI service returned no list of environments.");
        }

        var environments = new List<ServiceEnvironment>();
        foreach (var cloud in clouds)
        {
            if (TryCreateEnvironment(cloud) is { } environment)
            {
                environments.Add(environment);
            }
        }

        return environments;
    }

    private static ServiceEnvironment? TryCreateEnvironment(CloudEnvironment cloud)
    {
        if (cloud.CloudName is not { Length: > 0 } name || s_internalClouds.Contains(name))
        {
            return null;
        }

        var entra = cloud.FindService("aad");
        var service = cloud.FindService("powerbi-backend");

        // Sign in with the Power BI Desktop app registration, as 1.0.x does. It already has the permissions on
        // the Power BI service and needs no administrator consent in each tenant.
        var client = cloud.FindClient("powerbi-desktop");

        var authority = ServiceRequest.ParseHttpsUri(entra?.Endpoint);
        var serviceAddress = ServiceRequest.ParseHttpsUri(service?.Endpoint);
        var resource = service?.ResourceId;
        var clientId = client?.AppId;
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

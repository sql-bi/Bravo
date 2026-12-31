using System;
using Microsoft.AnalysisServices;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Represents a token for the Power BI service, with the account and the cloud that it belongs to. It isn't a record,
/// because a record's <see cref="object.ToString"/> would print the token.
/// </summary>
internal sealed class ServiceToken(
    string value,
    DateTimeOffset expiresOn,
    string email,
    string tenantId,
    ServiceCloud cloud)
{
    public string Value { get; } = value;

    public DateTimeOffset ExpiresOn { get; } = expiresOn;

    public string Email { get; } = email;

    public string TenantId { get; } = tenantId;

    public ServiceCloud Cloud { get; } = cloud;

    /// <summary>
    /// Converts the token to the type that the Analysis Services client libraries use.
    /// </summary>
    public AccessToken ToAccessToken()
    {
        return new AccessToken(Value, ExpiresOn);
    }
}

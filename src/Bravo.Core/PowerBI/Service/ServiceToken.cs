namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Represents a token for the Power BI service, with the account and the cloud that it belongs to. It isn't a record,
/// because a record's <see cref="object.ToString"/> would print the token.
/// </summary>
internal sealed class ServiceToken(string value, string email, ServiceCloud cloud)
{
    public string Value { get; } = value;

    public string Email { get; } = email;

    public ServiceCloud Cloud { get; } = cloud;
}

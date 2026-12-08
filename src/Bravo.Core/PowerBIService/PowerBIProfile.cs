using System;

namespace Bravo.Core.PowerBIService;

// A class rather than a record, so that its ToString method doesn't print the account.
/// <summary>
/// Represents the account that is signed in to the Power BI service, with its environment, the cluster that serves
/// its tenant, and the credential that provides its access tokens.
/// </summary>
/// <remarks>
/// A profile lasts until the next sign-in, the sign-out, or the end of the process.
/// </remarks>
public sealed class PowerBIProfile
{
    /// <summary>
    /// Gets the environment that the account signed in to.
    /// </summary>
    public required PowerBIEnvironment Environment { get; init; }

    /// <summary>
    /// Gets the base address of the Power BI cluster that serves the account's tenant.
    /// </summary>
    public required Uri ClusterAddress { get; init; }

    /// <summary>
    /// Gets the credential that provides the account's access tokens.
    /// </summary>
    public required IPowerBICredential Credential { get; init; }

    /// <summary>
    /// Gets the sign-in method that the policy or the option selected when the account signed in.
    /// </summary>
    public required SignInMethod SignInMethod { get; init; }

    /// <summary>
    /// Gets the signed-in account.
    /// </summary>
    public SignedInAccount Account => Credential.Account;
}

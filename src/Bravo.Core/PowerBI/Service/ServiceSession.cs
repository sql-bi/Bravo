using System;
using System.Diagnostics.CodeAnalysis;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Represents the user's Power BI account while Bravo is running.
/// </summary>
/// <param name="Account">The account.</param>
/// <param name="ClusterAddress">
/// The address of the cluster that serves the user's organization, or <see langword="null"/> if Bravo only remembers
/// the account and the user has to sign in again.
/// </param>
internal sealed record ServiceSession(ServiceAccount Account, Uri? ClusterAddress)
{
    [MemberNotNullWhen(true, nameof(ClusterAddress))]
    public bool IsSignedIn => ClusterAddress is not null;
}

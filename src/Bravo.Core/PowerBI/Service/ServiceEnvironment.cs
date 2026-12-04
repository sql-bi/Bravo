using System;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// A Power BI cloud environment, such as the commercial cloud or a US Government cloud.
/// </summary>
/// <remarks>
/// The host reads every value from the Power BI service. The web UI identifies an environment by
/// <see cref="Name"/> only and never sends an authority, client ID, or address.
/// </remarks>
public sealed record ServiceEnvironment
{
    /// <summary>
    /// The cloud name that the service uses, such as <c>GlobalCloud</c>.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// The display text shown when the user chooses between environments.
    /// </summary>
    public required string Description { get; init; }

    /// <summary>
    /// The Microsoft Entra ID authority for this cloud, such as <c>https://login.microsoftonline.com/common</c>.
    /// </summary>
    public required Uri Authority { get; init; }

    /// <summary>
    /// The client ID of the app registration used to sign in.
    /// </summary>
    public required string ClientId { get; init; }

    /// <summary>
    /// The resource to request access tokens for, such as <c>https://analysis.windows.net/powerbi/api</c>.
    /// </summary>
    public required string Resource { get; init; }

    /// <summary>
    /// The base address of the Power BI service in this cloud, such as <c>https://api.powerbi.com</c>.
    /// </summary>
    public required Uri ServiceAddress { get; init; }

    /// <summary>
    /// The access token scope: every permission that the app registration has on <see cref="Resource"/>.
    /// </summary>
    public string Scope => $"{Resource.TrimEnd('/')}/.default";
}

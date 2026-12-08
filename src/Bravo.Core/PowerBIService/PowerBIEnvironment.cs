using System;

namespace Bravo.Core.PowerBIService;

/// <summary>
/// Represents a Power BI cloud environment, such as the commercial cloud or a US Government cloud, as the Power BI
/// service describes it for an account.
/// </summary>
/// <remarks>
/// The host reads every value from the Power BI service. The web UI identifies an environment by
/// <see cref="Name"/> only, and never sends an authority, a client ID, or an address.
/// </remarks>
public sealed record PowerBIEnvironment
{
    /// <summary>
    /// Gets the cloud name that the Power BI service uses, such as <c>GlobalCloud</c>.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// Gets the text that a user who chooses between environments sees, such as <c>Power BI for US Government</c>.
    /// </summary>
    public required string Description { get; init; }

    /// <summary>
    /// Gets the Microsoft Entra ID authority that signs accounts in, such as
    /// <c>https://login.microsoftonline.com/common</c>.
    /// </summary>
    public required Uri Authority { get; init; }

    /// <summary>
    /// Gets the client ID of the application registration that signs accounts in.
    /// </summary>
    public required string ClientId { get; init; }

    /// <summary>
    /// Gets the resource that access tokens are requested for, such as
    /// <c>https://analysis.windows.net/powerbi/api</c>.
    /// </summary>
    public required string Resource { get; init; }

    /// <summary>
    /// Gets the base address of the Power BI service, such as <c>https://api.powerbi.com/</c>.
    /// </summary>
    public required Uri ServiceAddress { get; init; }

    // The scope is the resource followed by "/.default", even when the resource ends with a slash:
    // https://learn.microsoft.com/entra/identity-platform/msal-v1-app-scopes
    /// <summary>
    /// Gets the scope of an access token, which grants every permission that the application registration has on
    /// <see cref="Resource"/>.
    /// </summary>
    public string Scope => $"{Resource}/.default";
}

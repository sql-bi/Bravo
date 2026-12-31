using System;
using System.Diagnostics.CodeAnalysis;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Represents the name of a semantic model, as a connection to its workspace specifies it.
/// </summary>
/// <param name="Organization">
/// The organization that owns the workspace: its tenant ID, a domain, or "myorg" for the user's own organization.
/// </param>
/// <param name="WorkspaceName">The name of the workspace.</param>
/// <param name="Name">
/// The name of the semantic model. If several in the workspace have the same name, a hyphen and the ID follow it.
/// </param>
internal sealed record ServiceSemanticModelName(string Organization, string WorkspaceName, string Name)
{
    // The name that stands for the user's own organization.
    private const string OwnOrganization = "myorg";
    private const string Scheme = "powerbi";

    /// <summary>
    /// Creates a name that no other semantic model in the workspace has.
    /// </summary>
    public static string CreateUniqueName(string name, string id)
    {
        return $"{name}-{id}";
    }

    /// <summary>
    /// Parses the address of a workspace, such as powerbi://api.powerbi.com/v1.0/myorg/Sales%20Workspace. The v2.0
    /// address of a personal workspace isn't supported. For the format, see
    /// https://learn.microsoft.com/fabric/enterprise/powerbi/service-premium-connect-tools#connecting-to-a-premium-workspace
    /// </summary>
    public static bool TryParse(
        string workspaceAddress,
        string name,
        [NotNullWhen(true)] out ServiceSemanticModelName? result)
    {
        // An unescaped # in the name of the workspace starts a fragment, and what's left could be another workspace.
        if (Uri.TryCreate(workspaceAddress, UriKind.Absolute, out var address)
            && address is { Scheme: Scheme, Fragment: "" }
            && address.AbsolutePath.TrimEnd('/').Split('/') is ["", "v1.0", var organization, var workspaceName])
        {
            result = new ServiceSemanticModelName(organization, Uri.UnescapeDataString(workspaceName), name);

            return true;
        }

        result = null;

        return false;
    }

    /// <summary>
    /// Determines whether the semantic model is in the organization of an account. An organization can have several
    /// domains, but Bravo knows only the one in the account's email address.
    /// </summary>
    public bool IsInOrganizationOf(ServiceToken token)
    {
        return AreEqual(Organization, OwnOrganization)
            || AreEqual(Organization, token.TenantId)
            || token.Email.EndsWith($"@{Organization}", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Determines whether a semantic model has this name and is in this workspace. It doesn't check the organization,
    /// which <see cref="ServiceSemanticModel"/> doesn't have.
    /// </summary>
    public bool Matches(ServiceSemanticModel model)
    {
        return AreEqual(WorkspaceName, model.WorkspaceName)
            && (AreEqual(Name, model.Name) || AreEqual(Name, CreateUniqueName(model.Name, model.Id)));
    }

    // The service doesn't distinguish between uppercase and lowercase letters in names.
    private static bool AreEqual(string name, string? other)
    {
        return string.Equals(name, other, StringComparison.OrdinalIgnoreCase);
    }
}

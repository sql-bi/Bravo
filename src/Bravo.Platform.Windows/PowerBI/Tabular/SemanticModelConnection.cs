using System;
using System.Collections.Immutable;
using System.Linq;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Service;

namespace Bravo.Platform.Windows.PowerBI.Tabular;

/// <summary>
/// Builds the connection to a semantic model that the Power BI service listed for a session.
/// </summary>
internal static class SemanticModelConnection
{
    // The connection crosses the internet to a service that must first locate the workspace and the model, so it
    // gets more time than a connection to a local engine. The value hasn't been measured.
    private static readonly TimeSpan s_xmlaConnectTimeout = TimeSpan.FromSeconds(60);

    private static readonly TimeSpan s_onPremisesConnectTimeout = TimeSpan.FromSeconds(15);

    // Servers that the Analysis Services client library signs in to with Microsoft Entra ID.
    private static readonly ImmutableArray<string> s_cloudSchemes =
        ["powerbi://", "pbiazure://", "pbidedicated://", "asazure://", "link://"];

    /// <summary>
    /// Returns the connection for <paramref name="model"/>, a model from the list of <paramref name="session"/>.
    /// </summary>
    /// <remarks>
    /// Every connection value comes from that list and from the session. None comes from a request.
    /// </remarks>
    /// <exception cref="BravoException">
    /// <see cref="ErrorCode.SemanticModelConnectionNotSupported"/>: the application can't open a tabular session
    /// on the model.
    /// </exception>
    public static TabularConnection Create(SemanticModel model, ServiceSession session)
    {
        return model.Access switch
        {
            SemanticModelAccess.XmlaEndpoint when model.WorkspaceName is { Length: > 0 } workspaceName
                => ForXmlaEndpoint(model, workspaceName, session),
            SemanticModelAccess.OnPremisesAnalysisServices
                => ForOnPremisesServer(model),
            SemanticModelAccess.AzureAnalysisServices
                => throw NotSupported("The semantic model has a live connection to Azure Analysis Services, which the application does not support."),
            _ => throw NotSupported("The workspace of the semantic model has no XMLA endpoint."),
        };
    }

    private static TabularConnection ForXmlaEndpoint(SemanticModel model, string workspaceName, ServiceSession session)
    {
        // The XMLA endpoint address of a workspace on the tenant's cluster, in the form that 1.0.x uses. "myorg"
        // stands for the account's tenant:
        // https://learn.microsoft.com/fabric/enterprise/powerbi/service-premium-connect-tools#connecting-to-a-premium-workspace
        var dataSource = $"powerbi://{session.ClusterAddress.Host}/v1.0/myorg/{Uri.EscapeDataString(workspaceName)}";

        return new TabularConnection
        {
            DataSource = dataSource,
            DatabaseId = model.Id,
            DatabaseName = model.Name,
            Credential = session.Credential,
            ConnectTimeout = s_xmlaConnectTimeout,
        };
    }

    private static TabularConnection ForOnPremisesServer(SemanticModel model)
    {
        if (model.OnPremisesServerName is not { Length: > 0 } serverName
            || model.OnPremisesDatabaseName is not { Length: > 0 } databaseName)
        {
            throw NotSupported("The Power BI service returned no server or database for the live connection of the semantic model.");
        }

        // This connection uses the user's Windows identity. For a cloud server, the client library would sign in
        // on its own, in its own window.
        if (s_cloudSchemes.Any(scheme => serverName.StartsWith(scheme, StringComparison.OrdinalIgnoreCase)))
        {
            throw NotSupported("The semantic model has a live connection to a cloud service, which the application does not support.");
        }

        return new TabularConnection
        {
            DataSource = serverName,
            DatabaseName = databaseName,
            ConnectTimeout = s_onPremisesConnectTimeout,
        };
    }

    private static BravoException NotSupported(string message)
    {
        return new BravoException(ErrorCode.SemanticModelConnectionNotSupported, message);
    }
}

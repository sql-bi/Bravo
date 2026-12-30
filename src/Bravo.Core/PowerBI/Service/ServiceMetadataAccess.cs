namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Specifies whether the user can read the definition of a semantic model and, if not, why. Without access, Bravo can
/// only list the tables and read their data.
/// </summary>
internal enum ServiceMetadataAccess
{
    Granted,

    /// <summary>
    /// The workspace has no capacity with an XMLA endpoint.
    /// </summary>
    XmlaNotSupported,

    /// <summary>
    /// An administrator has turned off the XMLA endpoint of the capacity.
    /// </summary>
    XmlaDisabled,

    /// <summary>
    /// The user can only query the semantic model.
    /// </summary>
    WritePermissionRequired,

    /// <summary>
    /// The XMLA endpoint didn't give access to the definition, although the service reported that the user can read it.
    /// </summary>
    XmlaRefused,
}

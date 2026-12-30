using System.Collections.Generic;
using Bravo.Core.DataModel;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Represents what the user can read of a semantic model: its definition, or only its tables.
/// </summary>
/// <param name="Name">The current name of the semantic model.</param>
/// <param name="WorkspaceName">The current name of the workspace.</param>
/// <param name="MetadataAccess">Whether the user can read the definition of the model.</param>
/// <param name="IsReadOnly">Whether the XMLA endpoint refuses every change.</param>
/// <param name="Model">The model, or <see langword="null"/> if the user can't read its definition.</param>
/// <param name="Tables">The tables, if the user can't read the definition of the model.</param>
/// <param name="XmlaError">The error from the XMLA endpoint, if Bravo tried to use it and failed.</param>
internal sealed record ServiceSemanticModelContent(
    string Name,
    string WorkspaceName,
    ServiceMetadataAccess MetadataAccess,
    bool IsReadOnly,
    Model? Model,
    IReadOnlyList<ServiceTable> Tables,
    Error? XmlaError = null);

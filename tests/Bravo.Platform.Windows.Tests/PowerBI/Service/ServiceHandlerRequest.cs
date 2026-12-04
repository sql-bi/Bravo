using System;
using System.Net.Http;

namespace Bravo.Platform.Windows.Tests.PowerBI.Service;

/// <summary>
/// A request that a <see cref="ServiceHandler"/> received. <c>Authorization</c> is the value of the header with
/// that name, such as <c>Bearer token</c>.
/// </summary>
internal sealed record ServiceHandlerRequest(
    HttpMethod Method,
    Uri Address,
    string? Authorization,
    string? ContentType,
    string? Body);

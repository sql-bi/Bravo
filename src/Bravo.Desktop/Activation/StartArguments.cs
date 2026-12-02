using Bravo.Core.Activation;
using Bravo.Desktop.Development;

namespace Bravo.Desktop.Activation;

/// <summary>
/// The parsed command line.
/// </summary>
/// <remarks>
/// <paramref name="Request"/> is the activation request, which the single-instance owner processes: this process,
/// or the running instance that receives it. <paramref name="Development"/> holds the <c>--dev-*</c> options. They
/// apply only to this process: they are not part of the request, so the running instance that receives the request
/// never sees them.
/// </remarks>
internal sealed record StartArguments(ActivationRequest Request, DevelopmentOptions Development);

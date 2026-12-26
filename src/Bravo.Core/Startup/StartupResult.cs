using Bravo.Core.PowerBI.Desktop;

namespace Bravo.Core.Startup;

/// <summary>
/// Represents what the page shows for a start of Bravo. Both values are set if the arguments identify a report but also
/// contain a mistake. Neither is set if there are no arguments.
/// </summary>
internal sealed record StartupResult(DesktopReport? Report, Error? Error);

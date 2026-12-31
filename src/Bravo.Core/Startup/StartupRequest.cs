namespace Bravo.Core.Startup;

/// <summary>
/// Represents a start of Bravo that the page hasn't handled yet.
/// </summary>
/// <param name="Arguments">The command-line arguments.</param>
/// <param name="ReportName">
/// The name of the report whose External Tools ribbon started Bravo, or <see langword="null"/> if something else did.
/// </param>
internal sealed record StartupRequest(CommandLineArguments Arguments, string? ReportName = null);

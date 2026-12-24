namespace Bravo.Core.Startup;

/// <summary>
/// The arguments that Bravo was started with. When the user clicks Bravo on the External Tools ribbon, Power BI Desktop
/// passes the location of the report's model.
/// </summary>
/// <param name="Server">
/// The server that hosts the model: a Power BI Desktop engine or, if the report uses a live connection, a remote server.
/// This is untrusted input, so never connect to it without validating it first.
/// </param>
/// <param name="Database">The database that contains the model.</param>
/// <param name="Error">The error in the arguments, if any. Valid arguments still have a value.</param>
internal sealed record StartupArguments(string? Server, string? Database, Error? Error)
{
    public static StartupArguments None { get; } = new(Server: null, Database: null, Error: null);
}

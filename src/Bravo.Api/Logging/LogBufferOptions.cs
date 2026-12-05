namespace Bravo.Api.Logging;

internal sealed class LogBufferOptions
{
    /// <summary>
    /// Gets or sets the maximum number of log records that the buffer keeps.
    /// </summary>
    /// <remarks>
    /// The default is larger than the number of records the host normally writes in one run.
    /// </remarks>
    public int Capacity { get; set; } = 1000;
}

namespace Bravo.Core.Policies;

internal enum PolicyError
{
    /// <summary>
    /// The policies can't be read. Don't treat them as not set: that would lift the organization's restrictions.
    /// </summary>
    ReadFailed,
}

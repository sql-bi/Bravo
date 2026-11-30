namespace Bravo.Core.Activation;

public enum ActivationPostResult
{
    Accepted,

    /// <summary>
    /// The channel is full: the consumer has not started yet, or reads more slowly than requests arrive.
    /// </summary>
    Full,

    /// <summary>
    /// The channel was completed: no consumer reads it any longer.
    /// </summary>
    Closed,
}

using System.Diagnostics.CodeAnalysis;

namespace Bravo.Platform.Windows.SingleInstance;

/// <summary>
/// The result of <see cref="SingleInstanceArbiter.Arbitrate"/>: this process is the single-instance owner, or it
/// delivered its request to the owner, or it could not deliver it.
/// </summary>
public sealed class ArbitrationResult
{
    private ArbitrationResult(InstanceOwnership? ownership, HandOverFailure? failure)
    {
        Ownership = ownership;
        Failure = failure;
    }

    /// <summary>
    /// The ownership when this process is the owner, otherwise <see langword="null"/>.
    /// </summary>
    /// <remarks>
    /// The caller disposes it last, on the thread that called <see cref="SingleInstanceArbiter.Arbitrate"/>.
    /// </remarks>
    public InstanceOwnership? Ownership { get; }

    /// <summary>
    /// The reason why the request was not delivered, or <see langword="null"/> for the owner and after a
    /// successful delivery.
    /// </summary>
    public HandOverFailure? Failure { get; }

    [MemberNotNullWhen(true, nameof(Ownership))]
    public bool IsOwner => Ownership is not null;

    internal static ArbitrationResult Owner(InstanceOwnership ownership)
    {
        return new ArbitrationResult(ownership, failure: null);
    }

    internal static ArbitrationResult HandedOver()
    {
        return new ArbitrationResult(ownership: null, failure: null);
    }

    internal static ArbitrationResult Failed(HandOverFailure failure)
    {
        return new ArbitrationResult(ownership: null, failure);
    }
}

using System;

namespace Bravo.Core.Features.AnalyzeModel;

internal sealed class AnalyzeModelException : Exception
{
    public AnalyzeModelException(AnalyzeModelError error, string message)
        : base(message)
    {
        Error = error;
    }

    public AnalyzeModelException(AnalyzeModelError error, string message, Exception innerException)
        : base(message, innerException)
    {
        Error = error;
    }

    public AnalyzeModelError Error { get; }
}

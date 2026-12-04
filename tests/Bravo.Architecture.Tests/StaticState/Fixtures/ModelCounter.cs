using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;

namespace Bravo.Architecture.Tests.StaticState.Fixtures;

/// <summary>
/// Ordinary code for which the compiler and the <c>LoggerMessage</c> source generator emit static fields. For
/// example, the lambda is cached in a static field that is assigned on first use.
/// </summary>
internal sealed partial class ModelCounter(ILogger<ModelCounter> logger)
{
    private readonly ILogger<ModelCounter> _logger = logger;

    public int CountLongNames(IEnumerable<string> names)
    {
        var count = names.Count(name => name.Length > 10);
        Log.Counted(_logger, count);
        return count;
    }

    private static partial class Log
    {
        [LoggerMessage(Level = LogLevel.Information, Message = "Counted {Count} models with a long name")]
        public static partial void Counted(ILogger logger, int count);
    }
}

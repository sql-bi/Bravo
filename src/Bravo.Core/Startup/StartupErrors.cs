using System;
using System.Collections.Generic;

namespace Bravo.Core.Startup;

internal static class StartupErrors
{
    /// <param name="messages">One sentence for each mistake in the arguments.</param>
    public static Error InvalidArguments(IEnumerable<string> messages)
    {
        var exception = new ArgumentException(string.Join(' ', messages));

        return new("startup/invalid-arguments", "Bravo was started with invalid arguments.", exception);
    }
}

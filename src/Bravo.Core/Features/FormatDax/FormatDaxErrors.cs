using System;

namespace Bravo.Core.Features.FormatDax;

internal static class FormatDaxErrors
{
    public static Error NotConnected(Exception exception)
    {
        return new("format-dax/not-connected", "Bravo can't connect to the DAX Formatter service.", exception);
    }

    public static Error NotResponding(Exception exception)
    {
        return new("format-dax/not-responding", "The DAX Formatter service didn't respond in time.", exception);
    }

    public static Error ProxyAuthenticationRequired(Exception exception)
    {
        return new("format-dax/proxy-authentication-required", "The proxy server requires credentials.", exception);
    }

    public static Error ServiceUnavailable(Exception exception)
    {
        return new("format-dax/service-unavailable", "The DAX Formatter service isn't available.", exception);
    }
}

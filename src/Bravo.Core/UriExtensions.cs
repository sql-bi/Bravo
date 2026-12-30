using System;

namespace Bravo.Core;

internal static class UriExtensions
{
    extension(Uri address)
    {
        public bool IsHttps => address.IsAbsoluteUri && address.Scheme == Uri.UriSchemeHttps;
    }
}

using System;
using Microsoft.AspNetCore.Authentication;

namespace Bravo.Host.Authentication;

internal sealed class ApiTokenAuthenticationOptions : AuthenticationSchemeOptions
{
    public string Token { get; set; } = string.Empty;

    public override void Validate()
    {
        base.Validate();

        if (string.IsNullOrEmpty(Token))
        {
            throw new InvalidOperationException("The API token is not set.");
        }
    }
}

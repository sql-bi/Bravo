using System;
using System.Linq;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace Bravo.Api.Server;

internal sealed class ServerAddressProvider(IServer server) : IApiAddressProvider
{
    private readonly IServer _server = server;

    public Uri GetAddress()
    {
        // Kestrel adds the address of its endpoint, with the assigned port, to IServerAddressesFeature.Addresses
        // when it starts. Before that the collection is empty.
        var address = _server.Features.Get<IServerAddressesFeature>()?.Addresses.FirstOrDefault();
        if (address is null)
        {
            throw new InvalidOperationException("The API has no address before the host has started.");
        }

        return new Uri(address);
    }
}

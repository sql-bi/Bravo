using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Network;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Api.Network;

internal static class NetworkEndpoints
{
    private const string Tag = "Network";

    public static void MapNetwork(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/network/proxy-credentials/prompt", PromptProxyCredentialsAsync)
            .WithName("PromptProxyCredentials")
            .WithTags(Tag)
            .WithSummary(
                "Prompts the user for the proxy credentials in the Windows credential dialog and stores them in "
                + "Windows Credential Manager. The response is sent after the user closes the dialog. Aborting the "
                + "request doesn't close the dialog, and the credentials that the user enters are still stored. A "
                + "request that is sent while the dialog is open gets the same response and opens no other dialog.")
            .ProducesProblem(StatusCodes.Status409Conflict);

        routes.MapDelete("/network/proxy-credentials", DeleteProxyCredentials)
            .WithName(nameof(DeleteProxyCredentials))
            .WithTags(Tag)
            .WithSummary("Deletes the stored proxy credentials. Does nothing if none are stored.")
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Ok<ProxyCredentialsPromptResult>> PromptProxyCredentialsAsync(
        ProxyCredentialProvider provider,
        CancellationToken cancellationToken)
    {
        var credential = await provider.GetAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.Ok(new ProxyCredentialsPromptResult { Entered = credential is not null });
    }

    private static NoContent DeleteProxyCredentials(IProxyCredentialStore store)
    {
        store.Remove();

        return TypedResults.NoContent();
    }
}

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Service;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Api.PowerBI.Service;

internal static class ServiceAccountEndpoints
{
    private const string Tag = "Power BI service";

    public static void MapServiceAccount(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/power-bi/service/environments/discover", DiscoverServiceEnvironmentsAsync)
            .WithName("DiscoverServiceEnvironments")
            .WithTags(Tag)
            .WithSummary(
                "Returns the Power BI environments of the account with the given email address: usually one, "
                + "more for an account that belongs to several clouds, none if the service doesn't know the "
                + "account. Requires no sign-in. Errors: ServiceRequestFailed if the service returns an "
                + "unexpected response; a network error code, such as ServerUnreachable or "
                + "ProxyAuthenticationRequired, if the request doesn't reach the service.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

        // The only route that shows a sign-in window. Every other route responds to a missing sign-in with
        // SignInRequired.
        routes.MapPost("/power-bi/service/account/sign-in", SignInAsync)
            .WithName("SignIn")
            .WithTags(Tag)
            .WithSummary(
                "Signs an account in to the Power BI service in one of its environments and makes it the "
                + "application's account. An account with a valid cached sign-in signs in immediately. "
                + "Otherwise the host shows the Windows sign-in window or, if the "
                + "UseSystemBrowserForAuthentication option or policy is set, opens the sign-in page in the "
                + "system browser. The response arrives when the user signs in or closes the window, which can "
                + "take minutes, and contains no account if the user closed the window. Aborting the request "
                + "stops the wait. Errors: SignInFailed if Microsoft Entra ID rejects the sign-in or the account "
                + "doesn't have the environment; SignInTimedOut after five minutes; SignInInProgress while "
                + "another sign-in or sign-out is running or its window is still open; ServiceRequestFailed; a "
                + "network error code if a request doesn't reach its server.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

        routes.MapPost("/power-bi/service/account/sign-in-silently", SignInSilentlyAsync)
            .WithName("SignInSilently")
            .WithTags(Tag)
            .WithSummary(
                "Signs an account in to the Power BI service silently, using the tokens cached by a previous "
                + "session, and makes it the application's account. The response contains no account if user "
                + "interaction is required; the current account is then left unchanged. Errors: SignInFailed if "
                + "the account doesn't have the environment; SignInInProgress while another sign-in or sign-out "
                + "is running; ServiceRequestFailed; a network error code if a request doesn't reach its server.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

        routes.MapPost("/power-bi/service/account/sign-out", SignOutAsync)
            .WithName("SignOut")
            .WithTags(Tag)
            .WithSummary(
                "Signs the application's account out of the Power BI service, so that the next sign-in shows a "
                + "window. Does nothing if no account is signed in. Errors: SignInInProgress while a sign-in is "
                + "running or its window is still open.")
            .ProducesProblem(StatusCodes.Status409Conflict);

        routes.MapGet("/power-bi/service/account/picture", GetAccountPictureAsync)
            .WithName("GetAccountPicture")
            .WithTags(Tag)
            .WithSummary(
                "Returns the signed-in account's picture. The response contains no picture if the account has "
                + "none. Errors: SignInRequired if no account is signed in.")
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Ok<ServiceEnvironmentDetails[]>> DiscoverServiceEnvironmentsAsync(
        DiscoverServiceEnvironmentsRequest request,
        IServiceDiscovery discovery,
        CancellationToken cancellationToken)
    {
        var environments = await discovery.DiscoverEnvironmentsAsync(request.Email, cancellationToken).ConfigureAwait(false);

        return TypedResults.Ok(environments.Select(ServiceEnvironmentDetails.FromEnvironment).ToArray());
    }

    private static async Task<Ok<SignInResult>> SignInAsync(
        SignInRequest request,
        ServiceSignIn signIn,
        CancellationToken cancellationToken)
    {
        var account = await signIn.SignInAsync(request.Email, request.EnvironmentName, cancellationToken).ConfigureAwait(false);

        return TypedResults.Ok(SignInResult.FromAccount(account));
    }

    private static async Task<Ok<SignInResult>> SignInSilentlyAsync(
        SignInRequest request,
        ServiceSignIn signIn,
        CancellationToken cancellationToken)
    {
        var account = await signIn
            .SignInSilentlyAsync(request.Email, request.EnvironmentName, cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok(SignInResult.FromAccount(account));
    }

    private static async Task<NoContent> SignOutAsync(ServiceSignOut signOut, CancellationToken cancellationToken)
    {
        await signOut.SignOutAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    private static async Task<Ok<AccountPictureDetails>> GetAccountPictureAsync(
        AccountPicture picture,
        CancellationToken cancellationToken)
    {
        var dataUrl = await picture.GetDataUrlAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.Ok(new AccountPictureDetails { Picture = dataUrl });
    }
}

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBIService;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Api.PowerBIService;

internal static class PowerBIServiceEndpoints
{
    private const string Tag = "Power BI service";

    public static void MapPowerBIService(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/power-bi/service/environments/discover", DiscoverServiceEnvironmentsAsync)
            .WithName("DiscoverServiceEnvironments")
            .WithTags(Tag)
            .WithSummary(
                "Returns the Power BI environments of the account with the specified email address: usually one, more "
                + "for an account that belongs to several clouds, and none if the service doesn't know the account. "
                + "No sign-in is needed. If the service returns an unexpected response, or the service address that is "
                + "configured for the computer can't be used, the host returns the ServiceRequestFailed error. If the "
                + "request doesn't reach the service, it returns a network error, such as ServerUnreachable or "
                + "ProxyAuthenticationRequired.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

        // The only route that shows a sign-in window. The routes that need a signed-in account answer SignInRequired
        // when none is signed in.
        routes.MapPost("/power-bi/service/account/sign-in", SignInAsync)
            .WithName("SignIn")
            .WithTags(Tag)
            .WithSummary(
                "Signs an account in to the Power BI service in one of its environments and makes it the account of the "
                + "application. An account whose tokens are still valid signs in at once. Otherwise the host shows the "
                + "Windows sign-in window or, if the UseSystemBrowserForAuthentication option or policy is set, opens "
                + "the sign-in page in the system browser. The response arrives when the user signs in or closes the "
                + "window, which can take minutes, and it has no account if the user closed the window. Aborting the "
                + "request stops the wait. The host returns the SignInFailed error if Microsoft Entra ID rejects the "
                + "sign-in or the account doesn't have the environment, SignInTimedOut after five minutes, "
                + "SignInInProgress while another sign-in or sign-out runs or its window is still open, "
                + "ServiceRequestFailed if the service returns an unexpected response, and a network error if a request "
                + "doesn't reach its server.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

        routes.MapPost("/power-bi/service/account/sign-in-silently", SignInSilentlyAsync)
            .WithName("SignInSilently")
            .WithTags(Tag)
            .WithSummary(
                "Signs an account in to the Power BI service with the tokens that an earlier sign-in cached, without a "
                + "window, and makes it the account of the application. The response has no account if the sign-in "
                + "needs user interaction, and the current account is then unchanged. The host returns the errors of "
                + "SignIn, except SignInTimedOut.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

        routes.MapPost("/power-bi/service/account/sign-out", SignOutAsync)
            .WithName("SignOut")
            .WithTags(Tag)
            .WithSummary(
                "Signs the account of the application out of the Power BI service, so that the next sign-in shows a "
                + "window. Does nothing if no account is signed in. The host returns the SignInInProgress error while a "
                + "sign-in runs or its window is still open.")
            .ProducesProblem(StatusCodes.Status409Conflict);

        routes.MapGet("/power-bi/service/account/picture", GetAccountPictureAsync)
            .WithName("GetAccountPicture")
            .WithTags(Tag)
            .WithSummary(
                "Returns the picture of the signed-in account. The response has no picture if the account has none or "
                + "the service answers with an error status. The host returns the SignInRequired error if no account is "
                + "signed in or the account must sign in again, SignInFailed if Microsoft Entra ID rejects the renewal of "
                + "the access token, ServiceRequestFailed if the request fails for a reason that has no network error "
                + "code, and a network error if the request doesn't reach its server.")
            .ProducesProblem(StatusCodes.Status409Conflict);

        routes.MapGet("/power-bi/service/semantic-models", ListSemanticModelsAsync)
            .WithName("ListSemanticModels")
            .WithTags(Tag)
            .WithSummary(
                "Lists the Power BI semantic models that the signed-in account can access, in no particular order. The "
                + "host reads the list from the service for every request. It returns the SignInRequired error if no "
                + "account is signed in or the account must sign in again, SignInFailed if Microsoft Entra ID rejects "
                + "the renewal of the access token, ServiceRequestFailed if the service returns an unexpected response, "
                + "and a network error if a request doesn't reach its server.")
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Ok<ServiceEnvironmentDetails[]>> DiscoverServiceEnvironmentsAsync(
        DiscoverServiceEnvironmentsRequest request,
        IPowerBIGlobalServiceClient globalServiceClient,
        CancellationToken cancellationToken)
    {
        var environments = await globalServiceClient.DiscoverEnvironmentsAsync(request.Email, cancellationToken).ConfigureAwait(false);

        return TypedResults.Ok(environments.Select(ServiceEnvironmentDetails.FromEnvironment).ToArray());
    }

    private static async Task<Ok<SignInResult>> SignInAsync(
        SignInRequest request,
        PowerBISignInManager signInManager,
        CancellationToken cancellationToken)
    {
        var profile = await signInManager.SignInAsync(request.Email, request.EnvironmentName, cancellationToken).ConfigureAwait(false);

        return TypedResults.Ok(SignInResult.FromProfile(profile));
    }

    private static async Task<Ok<SignInResult>> SignInSilentlyAsync(
        SignInRequest request,
        PowerBISignInManager signInManager,
        CancellationToken cancellationToken)
    {
        var profile = await signInManager
            .SignInSilentlyAsync(request.Email, request.EnvironmentName, cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok(SignInResult.FromProfile(profile));
    }

    private static async Task<NoContent> SignOutAsync(PowerBISignInManager signInManager, CancellationToken cancellationToken)
    {
        await signInManager.SignOutAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    private static async Task<Ok<AccountPictureDetails>> GetAccountPictureAsync(
        PowerBISignInManager signInManager,
        IPowerBIGlobalServiceClient globalServiceClient,
        CancellationToken cancellationToken)
    {
        var profile = signInManager.GetRequiredProfile();
        var picture = await globalServiceClient.GetAccountPictureAsync(profile, cancellationToken).ConfigureAwait(false);

        return TypedResults.Ok(new AccountPictureDetails { Picture = picture });
    }

    private static async Task<Ok<SemanticModelDetails[]>> ListSemanticModelsAsync(
        PowerBISignInManager signInManager,
        ISemanticModelSource semanticModelSource,
        CancellationToken cancellationToken)
    {
        var profile = signInManager.GetRequiredProfile();
        var models = await semanticModelSource.GetSemanticModelsAsync(profile, cancellationToken).ConfigureAwait(false);

        return TypedResults.Ok(models.Select(SemanticModelDetails.FromModel).ToArray());
    }
}

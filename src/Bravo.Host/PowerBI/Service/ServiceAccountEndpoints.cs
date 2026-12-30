using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Service;
using Bravo.Host.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;

namespace Bravo.Host.PowerBI.Service;

internal static class ServiceAccountEndpoints
{
    public static void MapServiceAccountEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/power-bi/service/clouds/discover", DiscoverCloudsAsync);
        endpoints.MapGet("/power-bi/service/account", GetAccountAsync);
        endpoints.MapDelete("/power-bi/service/account", SignOutAsync);
        endpoints.MapGet("/power-bi/service/account/photo", GetPhotoAsync);
        endpoints.MapPost("/power-bi/service/account/sign-in", SignInAsync);
    }

    /// <summary>
    /// Returns the clouds that an account belongs to. The address is in the body, because URLs often end up in logs.
    /// </summary>
    private static async Task<Results<Ok<ServiceCloudInfo[]>, ProblemHttpResult>> DiscoverCloudsAsync(
        DiscoverCloudsRequest request,
        ServiceSignInManager signInManager,
        CancellationToken cancellationToken)
    {
        var result = await signInManager.DiscoverCloudsAsync(request.Email, cancellationToken);

        return result.ToHttpResult(clouds => clouds.Select(cloud => new ServiceCloudInfo(cloud)).ToArray());
    }

    /// <summary>
    /// Returns the account that is signed in or that Bravo remembers. Returns no content if there's none.
    /// </summary>
    private static async Task<Results<Ok<ServiceAccountInfo>, NoContent>> GetAccountAsync(
        ServiceSignInManager signInManager,
        CancellationToken cancellationToken)
    {
        var session = await signInManager.GetSessionAsync(cancellationToken);

        return session is null
            ? TypedResults.NoContent()
            : TypedResults.Ok(new ServiceAccountInfo(session));
    }

    private static async Task<Results<Ok<ServicePhotoInfo>, NoContent>> GetPhotoAsync(
        ServiceSignInManager signInManager,
        CancellationToken cancellationToken)
    {
        var photo = await signInManager.GetPhotoAsync(cancellationToken);

        return photo is null
            ? TypedResults.NoContent()
            : TypedResults.Ok(new ServicePhotoInfo(photo));
    }

    /// <summary>
    /// Signs the user in. Returns no content if the user cancels.
    /// </summary>
    private static async Task<Results<Ok<ServiceAccountInfo>, NoContent, ProblemHttpResult>> SignInAsync(
        SignInRequest request,
        ServiceSignInManager signInManager,
        IHostApplicationLifetime lifetime,
        CancellationToken cancellationToken)
    {
        // The user can close Bravo while a sign-in is pending in the browser.
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            lifetime.ApplicationStopping);
        try
        {
            var result = await signInManager.SignInAsync(request.Email, request.CloudName, cancellation.Token);
            if (result.IsSuccess)
            {
                return TypedResults.Ok(new ServiceAccountInfo(result.Value));
            }

            return result.Error == ServiceErrors.SignInCanceled
                ? TypedResults.NoContent()
                : result.Error.ToBadRequest();
        }
        catch (OperationCanceledException)
        {
            return TypedResults.NoContent();
        }
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> SignOutAsync(
        ServiceSignInManager signInManager,
        CancellationToken cancellationToken)
    {
        var result = await signInManager.SignOutAsync(cancellationToken);

        return result.ToHttpResult();
    }
}

using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Files;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Api.Files;

internal static class FilesEndpoints
{
    public static void MapFiles(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/files/choose", ChooseFileAsync)
            .WithName("ChooseFile")
            .WithTags("Files")
            .WithSummary(
                "Shows the Windows Open dialog so that the user can choose an existing file of the specified type, "
                + "and returns the path of the file. The file isn't opened. The response is sent after the user "
                + "closes the dialog. Aborting the request doesn't close the dialog. A request that is sent while "
                + "the dialog is open gets the same response and opens no other dialog.")
            .ProducesValidationProblem();
    }

    private static async Task<Ok<ChosenFile>> ChooseFileAsync(
        ChooseFileRequest request,
        IFilePicker filePicker,
        CancellationToken cancellationToken)
    {
        var path = await filePicker.PickAsync(request.Type, cancellationToken).ConfigureAwait(false);

        return TypedResults.Ok(new ChosenFile { Path = path });
    }
}

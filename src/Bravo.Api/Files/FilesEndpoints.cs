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
                "Asks the user for an existing file of a kind in the Windows dialog that opens a file, and answers "
                + "with its path when the user has closed the dialog. The dialog only gives the path: nothing opens "
                + "the file.")
            .ProducesValidationProblem();
    }

    private static async Task<Ok<ChosenFile>> ChooseFileAsync(
        ChooseFileRequest request,
        IFileChooser chooser,
        CancellationToken cancellationToken)
    {
        var path = await chooser.ChooseAsync(request.Type, cancellationToken).ConfigureAwait(false);

        return TypedResults.Ok(new ChosenFile { Path = path });
    }
}

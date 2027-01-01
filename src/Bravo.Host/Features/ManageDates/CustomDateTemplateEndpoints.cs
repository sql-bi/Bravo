using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Features.ManageDates;
using Bravo.Core.Files;
using Bravo.Core.Threading;
using Bravo.Host.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Host.Features.ManageDates;

/// <summary>
/// Maps the routes for the templates of the user and of the organization. The page never sends a path: the user picks
/// every file in a native dialog.
/// </summary>
internal static class CustomDateTemplateEndpoints
{
    public static void MapCustomDateTemplateEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var templates = endpoints.MapGroup("/custom-date-templates");
        templates.MapGet("", GetTemplatesAsync);
        templates.MapPost("", AddTemplateAsync);
        templates.MapPost("/pick", PickTemplateAsync);
        templates.MapDelete("/{templateId}", RemoveTemplate);
        templates.MapPost("/{templateId}/open-folder", OpenFolderAsync);
    }

    /// <summary>
    /// Asks the user for a package or a workspace, and adds it to the user's list. Returns no content if the user
    /// cancels.
    /// </summary>
    private static async Task<Results<Ok<CustomDateTemplateInfo>, NoContent, ProblemHttpResult>> AddTemplateAsync(
        IFilePicker filePicker,
        UserDateTemplates userTemplates,
        CancellationToken cancellationToken)
    {
        var path = await filePicker.PickFileAsync(
            [FileType.DateTemplatePackage, FileType.CodeWorkspace],
            cancellationToken);
        if (path is null)
        {
            return TypedResults.NoContent();
        }

        var entry = await Task.RunBlocking(() => UserDateTemplateEntry.Create(path)).WaitAsync(cancellationToken);
        if (!entry.IsSuccess)
        {
            return entry.Error.ToBadRequest();
        }

        var result = userTemplates.Add(entry.Value);

        return result.IsSuccess
            ? TypedResults.Ok(new CustomDateTemplateInfo(CustomDateTemplate.CreateUnread(entry.Value)))
            : result.Error.ToBadRequest();
    }

    private static async Task<Ok<CustomDateTemplatesResponse>> GetTemplatesAsync(
        [AsParameters] DateTemplatesQuery query,
        CustomDateTemplateReader templateReader,
        CancellationToken cancellationToken)
    {
        var templates = await templateReader.ReadAsync(query.Timeout, cancellationToken);

        return TypedResults.Ok(new CustomDateTemplatesResponse(templates));
    }

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> OpenFolderAsync(
        string templateId,
        UserDateTemplates userTemplates,
        IFileLauncher fileLauncher,
        CancellationToken cancellationToken)
    {
        if (userTemplates.Find(templateId) is not { } entry)
        {
            return TypedResults.NotFound();
        }

        var result = await Task.RunBlocking(() => entry.OpenFolder(fileLauncher)).WaitAsync(cancellationToken);

        return result.IsSuccess ? TypedResults.NoContent() : result.Error.ToBadRequest();
    }

    /// <summary>
    /// Asks the user for a package to use once on the Manage Dates page. Returns no content if the user cancels.
    /// </summary>
    private static async Task<Results<Ok<DateConfigurationInfo>, NoContent, ProblemHttpResult>> PickTemplateAsync(
        IFilePicker filePicker,
        DateTemplateProvider templateProvider,
        CancellationToken cancellationToken)
    {
        var path = await filePicker.PickFileAsync([FileType.DateTemplatePackage], cancellationToken);
        if (path is null)
        {
            return TypedResults.NoContent();
        }

        var choice = await templateProvider.OpenAsync(path, cancellationToken);

        return choice.IsSuccess
            ? TypedResults.Ok(new DateConfigurationInfo(choice.Value))
            : choice.Error.ToBadRequest();
    }

    /// <summary>
    /// Removes a template from the user's list. Its files stay.
    /// </summary>
    private static Results<NoContent, ProblemHttpResult> RemoveTemplate(
        string templateId,
        UserDateTemplates userTemplates)
    {
        return userTemplates.Remove(templateId).ToHttpResult();
    }
}

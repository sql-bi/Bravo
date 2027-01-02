using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.Features.ManageDates;
using Bravo.Core.Files;
using Bravo.Core.Threading;
using Bravo.Host.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Host.Features.ManageDates;

/// <summary>
/// Maps the routes for the user's and the organization's templates, and for creating new ones. The page never sends a
/// path: the user picks every file and folder in a native dialog.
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
        templates.MapPost("/{templateId}/open-workspace", OpenWorkspaceAsync);
        endpoints.MapGet("/date-templates", GetBuiltInTemplates);
        endpoints.MapPost("/date-template-workspaces", CreateWorkspaceAsync);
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
        var template = AddToList(entry, userTemplates);

        return template.IsSuccess ? TypedResults.Ok(template.Value) : template.Error.ToBadRequest();
    }

    private static Result<CustomDateTemplateInfo> AddToList(
        Result<UserDateTemplateEntry> entry,
        UserDateTemplates userTemplates)
    {
        if (!entry.IsSuccess)
        {
            return entry.Error;
        }

        var result = userTemplates.Add(entry.Value);

        return result.IsSuccess
            ? new CustomDateTemplateInfo(CustomDateTemplate.CreateUnread(entry.Value))
            : result.Error;
    }

    /// <summary>
    /// Asks the user for a folder, creates the workspace of a new template in it, and adds the template to the user's
    /// list. Returns no content if the user cancels.
    /// </summary>
    private static async Task<Results<Ok<CustomDateTemplateInfo>, NoContent, BadRequest, ProblemHttpResult>>
        CreateWorkspaceAsync(
            CreateWorkspaceRequest request,
            TemplateEditorConnection connection,
            // Without this attribute, a host whose program adds no file picker, as in some tests, doesn't start.
            [FromServices] IFilePicker filePicker,
            DateTemplateProvider templateProvider,
            UserDateTemplates userTemplates,
            CancellationToken cancellationToken)
    {
        // The page never sends a blank name, or the ID of a template that isn't in the list.
        var baseTemplate = templateProvider.BuiltInTemplates.FirstOrDefault(
            template => template.Id == request.BaseTemplateId);
        if (baseTemplate is null || string.IsNullOrWhiteSpace(request.Name))
        {
            return TypedResults.BadRequest();
        }

        var folder = await filePicker.PickSaveFolderAsync([], cancellationToken);
        if (folder is null)
        {
            return TypedResults.NoContent();
        }

        var entry = await Task
            .RunBlocking(() => UserDateTemplateEntry.CreateWithWorkspace(
                folder.Path,
                request.Name,
                baseTemplate,
                connection))
            .WaitAsync(cancellationToken);
        var template = AddToList(entry, userTemplates);

        return template.IsSuccess ? TypedResults.Ok(template.Value) : template.Error.ToBadRequest();
    }

    /// <summary>
    /// Returns the templates that a new one can start from.
    /// </summary>
    private static Ok<DateTemplateInfo[]> GetBuiltInTemplates(DateTemplateProvider templateProvider)
    {
        var templates = templateProvider.BuiltInTemplates.Select(template => new DateTemplateInfo(template));

        return TypedResults.Ok(templates.ToArray());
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
    /// Opens the workspace of a template in Visual Studio Code.
    /// </summary>
    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> OpenWorkspaceAsync(
        string templateId,
        TemplateEditorConnection connection,
        UserDateTemplates userTemplates,
        IFileLauncher fileLauncher,
        CancellationToken cancellationToken)
    {
        if (userTemplates.Find(templateId) is not { } entry)
        {
            return TypedResults.NotFound();
        }

        var result = await Task
            .RunBlocking(() => entry.OpenWorkspace(fileLauncher, connection))
            .WaitAsync(cancellationToken);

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

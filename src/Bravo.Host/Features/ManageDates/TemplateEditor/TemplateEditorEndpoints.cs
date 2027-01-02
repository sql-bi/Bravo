using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.Features.ManageDates;
using Bravo.Core.Files;
using Bravo.Core.PowerBI.Desktop;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Host.Features.ManageDates.TemplateEditor;

/// <summary>
/// Maps the Bravo 1.x routes that the published Visual Studio Code extension, Bravo Template Editor 1.0.1, still calls.
/// That version can't change. Once a new version calls the routes under <c>/api</c>, delete this folder, its tests, the
/// code in <see cref="BravoHostBuilder"/> that refers to it, and <see cref="DateTemplatePackage"/>.
/// </summary>
internal static class TemplateEditorEndpoints
{
    public static void MapTemplateEditorEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var editor = endpoints
            .MapGroup("/TemplateDevelopment")
            .RequireAuthorization(policy => policy
                .AddAuthenticationSchemes(TemplateEditorAuthenticationHandler.SchemeName)
                .RequireAuthenticatedUser());
        editor.MapGet("/GetReports", GetReports);
        editor.MapPost("/GetModel", GetModel);
        editor.MapPost("/GetPreviewChanges", GetPreviewChangesAsync);
        editor.MapGet("/PBIDesktopOpenPBIX", OpenReportAsync);
    }

    private static Ok<TemplateEditorReport[]> GetReports(
        // Without this attribute, a host whose program adds no such service, as in some tests, doesn't start.
        [FromServices] IDesktopInstanceDiscovery instanceDiscovery)
    {
        var instances = instanceDiscovery.GetInstances();

        return TypedResults.Ok(instances.Select(instance => new TemplateEditorReport(instance)).ToArray());
    }

    /// <summary>
    /// Returns an empty object. The extension asks for the report's model before each preview. It never reads the
    /// model, but without one it doesn't show the sample rows of a table.
    /// </summary>
    private static Ok<object> GetModel()
    {
        return TypedResults.Ok(new object());
    }

    /// <summary>
    /// Returns what a package would change in a report, without changing it.
    /// </summary>
    private static async Task<Results<Ok<TemplateEditorPreview>, ProblemHttpResult>> GetPreviewChangesAsync(
        TemplateEditorPreviewRequest request,
        [FromServices] IDesktopInstanceDiscovery instanceDiscovery,
        DesktopReportProvider reportProvider,
        CancellationToken cancellationToken)
    {
        var instance = instanceDiscovery
            .GetInstances()
            .FirstOrDefault(instance => instance.ProcessId == request.Report.Id);
        if (instance is null)
        {
            return CreateProblem(DesktopReportErrors.ReportClosed);
        }

        var package = new DateTemplatePackage(request.Settings.CustomPackagePath);
        var changes = await reportProvider.PreviewModelAsync(
            instance.Id,
            model => package.Preview(model, cancellationToken),
            request.Settings.PreviewRows,
            cancellationToken);

        return changes.IsSuccess
            ? TypedResults.Ok(new TemplateEditorPreview(changes.Value))
            : CreateProblem(changes.Error);
    }

    /// <summary>
    /// Opens a PBIX file and returns its report. Returns no content if the user closes Power BI Desktop before the
    /// report has loaded.
    /// </summary>
    private static async Task<Results<Ok<TemplateEditorReport>, NoContent, BadRequest, ProblemHttpResult>>
        OpenReportAsync(
            string path,
            DesktopFileOpener fileOpener,
            [FromServices] IDesktopInstanceDiscovery instanceDiscovery,
            CancellationToken cancellationToken)
    {
        if (!FileType.Pbix.Matches(path))
        {
            return TypedResults.BadRequest();
        }

        var report = await fileOpener.OpenAsync(path, cancellationToken);
        if (report.Error == DesktopReportErrors.ReportClosed)
        {
            return TypedResults.NoContent();
        }

        if (!report.IsSuccess)
        {
            return CreateProblem(report.Error);
        }

        var instance = instanceDiscovery
            .GetInstances()
            .FirstOrDefault(instance => instance.Id == report.Value.Id);

        return instance is null ? TypedResults.NoContent() : TypedResults.Ok(new TemplateEditorReport(instance));
    }

    /// <summary>
    /// Creates an error whose title and detail the extension shows to the user. The status is 422 because the extension
    /// expects a Bravo 1.x error number with a 400, and treats a 401, 403, 404 or 408 as a lost connection. The
    /// exception is left out, because only a caller with the API key may see it.
    /// </summary>
    private static ProblemHttpResult CreateProblem(Error error)
    {
        return TypedResults.Problem(
            error.Detail,
            statusCode: StatusCodes.Status422UnprocessableEntity,
            title: error.Message);
    }
}

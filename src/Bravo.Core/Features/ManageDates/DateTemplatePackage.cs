using System;
using System.Threading;
using Dax.Template;
using Dax.Template.Model;
using Model = Microsoft.AnalysisServices.Tabular.Model;

namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Represents the package of a template that its author is editing. Unlike <see cref="DateTablesUpdate"/>, it applies
/// the template as it is, without the options of the Manage Dates page.
/// </summary>
internal sealed class DateTemplatePackage(string path)
{
    private readonly string _path = path;

    /// <summary>
    /// Changes the model and returns everything that has changed. Use it only for a preview and never save the model:
    /// it lacks the options that <see cref="DateTablesUpdate.Apply"/> stores.
    /// </summary>
    public Result<ModelChanges> Preview(Model model, CancellationToken cancellationToken)
    {
        try
        {
            var engine = new Engine(Package.LoadFromFile(_path));
            engine.ApplyTemplates(model, cancellationToken);

            return Engine.GetModelChanges(model, cancellationToken);
        }
        // The library doesn't document the exceptions that it throws.
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return ManageDatesErrors.TemplateFailed(exception);
        }
    }
}

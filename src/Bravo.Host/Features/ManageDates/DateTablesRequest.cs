using System.Threading;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.Features.ManageDates;

namespace Bravo.Host.Features.ManageDates;

/// <summary>
/// Represents a template and the options to apply it with.
/// </summary>
internal sealed record DateTablesRequest(DateOptionsInfo Options, string? TemplateId = null)
{
    public async Task<Result<DateTablesUpdate>> CreateUpdateAsync(
        DateTemplateProvider templateProvider,
        CancellationToken cancellationToken)
    {
        var template = await templateProvider.FindAsync(TemplateId, cancellationToken);
        if (!template.IsSuccess)
        {
            return template.Error;
        }

        return new DateTablesUpdate(template.Value, Options.ToDateConfiguration(template.Value));
    }
}

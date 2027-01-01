using System;
using System.IO;
using System.Linq;
using Bravo.Core.Files;
using Bravo.Core.Policies;

namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Reads the organization's date templates from the folder that a group policy sets. The folder is usually on the
/// network, so this can take as long as Windows waits for a server.
/// </summary>
internal sealed class OrganizationDateTemplates(ApplicationPolicies policies)
{
    // By default, these options leave out hidden files, as Bravo 1.x does, but also hide that a folder can't be read.
    private static readonly EnumerationOptions s_enumerationOptions = new()
    {
        IgnoreInaccessible = false,
    };

    private readonly string? _folder = policies.CustomTemplatesOrganizationRepositoryPath;

    public Result<CustomDateTemplate[]> Read()
    {
        if (_folder is null)
        {
            return Array.Empty<CustomDateTemplate>();
        }

        try
        {
            return Directory
                .EnumerateFiles(_folder, $"*{FileType.DateTemplatePackage.Extension}", s_enumerationOptions)
                .Select(CustomDateTemplate.LoadFromOrganization)
                .ToArray();
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return ManageDatesErrors.OrganizationTemplatesNotReadable(exception);
        }
    }
}

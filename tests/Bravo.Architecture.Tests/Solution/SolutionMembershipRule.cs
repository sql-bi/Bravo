using System;
using System.Collections.Generic;
using System.Linq;
using Bravo.Architecture.Tests.ProjectReferences;

namespace Bravo.Architecture.Tests.Solution;

/// <summary>
/// A project that isn't listed in any solution is never built or tested, and nothing fails. This rule requires
/// every project to be in the solution, and requires the solution filter that is built on Linux to list
/// exactly the projects that don't target Windows.
/// </summary>
internal static class SolutionMembershipRule
{
    public static IEnumerable<string> FindViolations(
        IReadOnlyDictionary<string, ProjectFile> projects,
        IReadOnlyCollection<string> solutionProjects,
        IReadOnlyCollection<string> filterProjects)
    {
        foreach (var (path, project) in projects.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            if (!solutionProjects.Contains(path, StringComparer.Ordinal))
            {
                yield return $"{path}: the project is not listed in {RepositoryLayout.SolutionFileName}";
            }

            var isInFilter = filterProjects.Contains(path, StringComparer.Ordinal);
            if (project.TargetsWindows && isInFilter)
            {
                yield return $"{path}: the project targets Windows and is listed in {RepositoryLayout.FilterFileName}";
            }

            if (!project.TargetsWindows && !isInFilter)
            {
                yield return $"{path}: the project does not target Windows and is not listed in {RepositoryLayout.FilterFileName}";
            }
        }
    }
}

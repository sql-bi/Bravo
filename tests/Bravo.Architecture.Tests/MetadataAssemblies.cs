using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Bravo.Architecture.Tests;

/// <summary>
/// Loads assemblies into a <see cref="MetadataLoadContext"/> for inspection only. None of their code runs, so a
/// test running on any operating system can inspect an assembly that was built for Windows.
/// </summary>
internal sealed class MetadataAssemblies : IDisposable
{
    private readonly MetadataLoadContext _context;
    private readonly ImmutableArray<Assembly> _assemblies;

    private MetadataAssemblies(MetadataLoadContext context, ImmutableArray<Assembly> assemblies)
    {
        _context = context;
        _assemblies = assemblies;
    }

    // The types are usable until the instance is disposed.
    public IEnumerable<Type> Types => _assemblies.SelectMany(assembly => assembly.GetTypes());

    public static MetadataAssemblies Read(IReadOnlyCollection<string> paths)
    {
        var resolver = new PathAssemblyResolver(FindResolvableFiles(paths));
        var context = new MetadataLoadContext(resolver);
        return new MetadataAssemblies(context, [.. paths.Select(context.LoadFromAssemblyPath)]);
    }

    public Type GetType(Type type)
    {
        return Types.Single(candidate => candidate.FullName == type.FullName);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    // These files resolve the assembly references of the inspected assemblies: the inspected assemblies
    // themselves, the trusted platform assemblies of this process, the DLLs in the folder of each inspected
    // assembly, and the installed shared frameworks. Only one file is kept for each file name, because two
    // copies of the same assembly can't be loaded together.
    private static IEnumerable<string> FindResolvableFiles(IReadOnlyCollection<string> paths)
    {
        var trusted = (string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "";
        var loadable = trusted.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        var directories = paths.Select(path => Path.GetDirectoryName(path)!).Concat(FindInstalledFrameworks());
        var files = directories
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .SelectMany(directory => Directory.EnumerateFiles(directory, "*.dll"));

        return paths.Concat(loadable).Concat(files).DistinctBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase);
    }

    // The shared frameworks installed next to the runtime of this process, in the same version. A Windows
    // application runs on the Microsoft.WindowsDesktop.App shared framework, which a process that doesn't
    // target Windows doesn't load.
    private static IEnumerable<string> FindInstalledFrameworks()
    {
        var runtime = new DirectoryInfo(RuntimeEnvironment.GetRuntimeDirectory());
        var frameworks = runtime.Parent?.Parent?.EnumerateDirectories() ?? [];
        return frameworks.Select(framework => Path.Combine(framework.FullName, runtime.Name)).Where(Directory.Exists);
    }
}

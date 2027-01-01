using System;
using System.IO.Pipes;
using System.Linq;

namespace Bravo.Tests.Shared;

/// <summary>
/// Stands in for a file on a server that doesn't answer. It's a pipe that nobody writes to, so a program that reads it
/// waits until the pipe is closed. Then it finds an empty file.
/// </summary>
internal sealed class SlowFile : IDisposable
{
    // How often the file can be open at the same time.
    private const int InstanceCount = 8;

    private readonly NamedPipeServerStream[] _pipes;

    public SlowFile(string extension)
    {
        var name = $"Bravo.Tests-{Guid.NewGuid()}{extension}";
        Path = $@"\\.\pipe\{name}";
        _pipes =
        [
            .. Enumerable.Range(0, InstanceCount)
                .Select(_ => new NamedPipeServerStream(name, PipeDirection.InOut, InstanceCount)),
        ];
    }

    public string Path { get; }

    public void Dispose()
    {
        foreach (var pipe in _pipes)
        {
            pipe.Dispose();
        }
    }
}

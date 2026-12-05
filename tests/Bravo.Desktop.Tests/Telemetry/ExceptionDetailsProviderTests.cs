using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Bravo.Desktop.Telemetry;
using Xunit;

namespace Bravo.Desktop.Tests.Telemetry;

public sealed class ExceptionDetailsProviderTests
{
    private readonly ExceptionDetailsProvider _provider = new(new PersonalDataRedactor(@"C:\Users\jdoe", "jdoe", "LAPTOP-42"));

    [Fact]
    public void GetDetails_InnerExceptions_FollowTheExceptionThatContainsThem()
    {
        var exception = new InvalidOperationException("outer", new IOException("middle", new FormatException("inner")));

        var details = _provider.GetDetails(exception);

        Assert.Equal(
            [(1, 0, "System.InvalidOperationException"), (2, 1, "System.IO.IOException"), (3, 2, "System.FormatException")],
            details.Select(item => (item.Id, item.OuterId, item.TypeName)));
    }

    [Fact]
    public void GetDetails_AggregateException_ListsEachInnerExceptionWithItsOwn()
    {
        var exception = new AggregateException(
            new InvalidOperationException("first"),
            new IOException("second", new FormatException("inner of the second")));

        var details = _provider.GetDetails(exception);

        Assert.Equal(
            [(1, 0, "AggregateException"), (2, 1, "InvalidOperationException"), (3, 1, "IOException"), (4, 3, "FormatException")],
            details.Select(item => (item.Id, item.OuterId, item.TypeName.Split('.')[^1])));
    }

    [Fact]
    public void GetDetails_AggregateExceptionWithOneInnerException_StartsWithIt()
    {
        var exception = new AggregateException(new IOException("the only one", new FormatException("inner")));

        var details = _provider.GetDetails(exception);

        Assert.Equal(
            [(1, 0, "IOException"), (2, 1, "FormatException")],
            details.Select(item => (item.Id, item.OuterId, item.TypeName.Split('.')[^1])));
    }

    [Fact]
    public void GetDetails_MoreThanTenExceptions_ReturnsTheFirstTen()
    {
        Exception exception = new FormatException("innermost");
        for (var depth = 0; depth < 15; depth++)
        {
            exception = new InvalidOperationException($"level {depth}", exception);
        }

        var details = _provider.GetDetails(exception);

        Assert.Equal(ExceptionDetailsProvider.MaxExceptions, details.Count);
        Assert.Equal("level 14", details[0].Message);
    }

    [Fact]
    public void GetDetails_MessageWithPersonalData_RedactsIt()
    {
        var exception = new InvalidOperationException(
            @"Login failed for <pii>CONTOSO\jdoe</pii> on LAPTOP-42 reading C:\Users\jdoe\model.pbix.");

        var details = Assert.Single(_provider.GetDetails(exception));

        Assert.Equal(
            @"Login failed for <pii>[REDACTED]</pii> on %COMPUTERNAME% reading %USERPROFILE%\model.pbix.",
            details.Message);
    }

    // The ingestion endpoint doesn't accept an item that has a longer message.
    [Fact]
    public void GetDetails_MessageLongerThanTheLimit_TruncatesIt()
    {
        var exception = new InvalidOperationException(new string('x', ExceptionDetailsProvider.MaxMessageLength + 1000));

        var details = Assert.Single(_provider.GetDetails(exception));

        Assert.Equal(ExceptionDetailsProvider.MaxMessageLength, details.Message.Length);
    }

    // The full name of a generic type includes the assembly-qualified names of its type arguments.
    [Fact]
    public void GetDetails_TypeNameLongerThanTheLimit_TruncatesIt()
    {
        var argument = typeof(int);
        for (var depth = 0; depth < 12; depth++)
        {
            argument = typeof(Tuple<>).MakeGenericType(argument);
        }

        var exception = (Exception)Activator.CreateInstance(typeof(GenericException<>).MakeGenericType(argument))!;

        var details = Assert.Single(_provider.GetDetails(exception));

        Assert.True(exception.GetType().FullName!.Length > ExceptionDetailsProvider.MaxNameLength);
        Assert.Equal(exception.GetType().FullName![..ExceptionDetailsProvider.MaxNameLength], details.TypeName);
    }

    [Fact]
    public void GetDetails_ExceptionNeverThrown_HasNoStackFrames()
    {
        var details = Assert.Single(_provider.GetDetails(new InvalidOperationException("never thrown")));

        Assert.Empty(details.StackFrames);
        Assert.True(details.HasFullStack);
    }

    [Fact]
    public void GetDetails_ThrownException_StartsWithTheFrameThatThrew()
    {
        var exception = Catch(() => Throw());

        var details = Assert.Single(_provider.GetDetails(exception));

        var first = details.StackFrames[0];
        Assert.Equal((0, $"{typeof(ExceptionDetailsProviderTests).FullName}.{nameof(Throw)}"), (first.Level, first.Method));
        Assert.Equal(typeof(ExceptionDetailsProviderTests).Assembly.FullName, first.Assembly);
        Assert.True(first.Line > 0);
        Assert.Equal(Enumerable.Range(0, details.StackFrames.Count), details.StackFrames.Select(frame => frame.Level));
    }

    // The source directory in the debug symbols stands in for the user profile directory.
    [Fact]
    public void GetDetails_SourceFileInTheUserProfile_RedactsThePath()
    {
        var exception = Catch(() => Throw());
        var path = new StackTrace(exception, fNeedFileInfo: true).GetFrame(0)!.GetFileName()!;
        var directory = path[..path.LastIndexOfAny(['\\', '/'])];
        var provider = new ExceptionDetailsProvider(new PersonalDataRedactor(directory, "jdoe", "LAPTOP-42"));

        var details = Assert.Single(provider.GetDetails(exception));

        Assert.Equal("%USERPROFILE%" + path[directory.Length..], details.StackFrames[0].FileName);
    }

    // The Application Insights SDK does the same when it converts an exception itself. The first frames show
    // where the exception was thrown, and the last frames show where the call started.
    [Fact]
    public void GetDetails_StackLongerThanTheLimit_KeepsTheFramesAtBothEnds()
    {
        var exception = Catch(() => Recurse(400));
        var frameCount = new StackTrace(exception, fNeedFileInfo: true).FrameCount;

        var details = Assert.Single(_provider.GetDetails(exception));

        var frames = details.StackFrames;
        Assert.False(details.HasFullStack);
        Assert.InRange(frames.Sum(frame => frame.Length), 1, ExceptionDetailsProvider.MaxStackLength);
        Assert.Equal((0, frameCount - 1), (frames[0].Level, frames[^1].Level));
        Assert.True(frames.Zip(frames.Skip(1)).All(pair => pair.First.Level < pair.Second.Level));
    }

    private static Exception Catch(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            return exception;
        }

        throw new InvalidOperationException("Nothing was thrown.");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Throw()
    {
        throw new InvalidOperationException("thrown");
    }

    // The recursive call isn't a tail call, which the JIT compiler could turn into a jump, so every call adds a
    // stack frame.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Recurse(int depth)
    {
        if (depth == 0)
        {
            throw new InvalidOperationException("deep");
        }

        return Recurse(depth - 1) + 1;
    }

    private sealed class GenericException<T> : Exception;
}

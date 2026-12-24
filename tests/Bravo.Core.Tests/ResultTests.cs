using System;
using Xunit;

namespace Bravo.Core.Tests;

public sealed class ResultTests
{
    private static readonly Error s_error = new("test/failed", "The test failed.", new FormatException());

    [Fact]
    public void Success_HasNoError()
    {
        Assert.True(Result.Success.IsSuccess);
        Assert.Null(Result.Success.Error);
    }

    [Fact]
    public void Error_ConvertsToFailure()
    {
        Result result = s_error;

        Assert.False(result.IsSuccess);
        Assert.Same(s_error, result.Error);
    }

    [Fact]
    public void Value_ConvertsToSuccessWithoutError()
    {
        // The default value of a type is still a value.
        Result<int> result = 0;

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value);
        Assert.Null(result.Error);
    }

    [Fact]
    public void Error_ConvertsToFailureWithoutValue()
    {
        Result<int> result = s_error;

        Assert.False(result.IsSuccess);
        Assert.Same(s_error, result.Error);
        var exception = Assert.Throws<InvalidOperationException>(() => result.Value);
        Assert.Contains(s_error.Message, exception.Message);
        Assert.Same(s_error.Exception, exception.InnerException);
    }

    [Fact]
    public void NullError_IsNotSuccess()
    {
        Error error = null!;

        Assert.Throws<ArgumentNullException>(() => (Result)error);
        Assert.Throws<ArgumentNullException>(() => (Result<int>)error);
    }
}

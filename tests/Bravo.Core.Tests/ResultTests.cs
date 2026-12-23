using System;
using Xunit;

namespace Bravo.Core.Tests;

public sealed class ResultTests
{
    [Fact]
    public void Success_ConvertsToResultWithoutError()
    {
        Result<FormatException> result = Result.Success;

        Assert.True(result.IsSuccess);
        Assert.Throws<InvalidOperationException>(() => result.Error);
    }

    [Fact]
    public void Error_ConvertsToFailure()
    {
        var error = new FormatException();

        Result<FormatException> result = error;

        Assert.False(result.IsSuccess);
        Assert.Same(error, result.Error);
    }

    [Fact]
    public void Value_ConvertsToSuccessWithoutError()
    {
        // The default value of a type is still a value.
        Result<int, FormatException> result = 0;

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value);
        Assert.Throws<InvalidOperationException>(() => result.Error);
    }

    [Fact]
    public void Error_ConvertsToFailureWithoutValue()
    {
        var error = new FormatException();

        Result<int, FormatException> result = error;

        Assert.False(result.IsSuccess);
        Assert.Same(error, result.Error);
        var exception = Assert.Throws<InvalidOperationException>(() => result.Value);
        Assert.Same(error, exception.InnerException);
    }

    [Fact]
    public void NullError_IsNotSuccess()
    {
        FormatException error = null!;

        Assert.Throws<ArgumentNullException>(() => (Result<FormatException>)error);
        Assert.Throws<ArgumentNullException>(() => (Result<int, FormatException>)error);
    }
}

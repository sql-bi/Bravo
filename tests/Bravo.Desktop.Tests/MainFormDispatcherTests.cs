using System;
using System.Threading.Tasks;
using Xunit;

namespace Bravo.Desktop.Tests;

public sealed class MainFormDispatcherTests : IDisposable
{
    private readonly FakeMainForm _mainForm = new();
    private readonly MainFormDispatcher _dispatcher = new();

    public void Dispose()
    {
        _mainForm.Dispose();
    }

    [Fact]
    public async Task InvokeAsync_NoMainForm_ReturnsNullWithoutInvokingTheCallback()
    {
        var isInvoked = false;

        var result = await _dispatcher.InvokeAsync(
            _ =>
            {
                isInvoked = true;
                return "invoked";
            },
            TestContext.Current.CancellationToken);

        Assert.Null(result);
        Assert.False(isInvoked);
    }

    [Fact]
    public async Task InvokeAsync_AttachedMainForm_InvokesTheCallbackWithTheWindowHandle()
    {
        _dispatcher.Attach(_mainForm);

        var result = await _dispatcher.InvokeAsync(handle => $"{handle}", TestContext.Current.CancellationToken);

        Assert.Equal($"{FakeMainForm.Handle}", result);
    }

    [Fact]
    public async Task InvokeAsync_DetachedMainForm_ReturnsNull()
    {
        _dispatcher.Attach(_mainForm);
        _dispatcher.Detach();

        var result = await _dispatcher.InvokeAsync(_ => "invoked", TestContext.Current.CancellationToken);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetWindowHandleAsync_AttachedMainForm_ReturnsTheWindowHandle()
    {
        _dispatcher.Attach(_mainForm);

        var handle = await _dispatcher.GetWindowHandleAsync(TestContext.Current.CancellationToken);

        Assert.Equal(FakeMainForm.Handle, handle);
    }

    [Fact]
    public async Task GetWindowHandleAsync_NoMainForm_ReturnsNull()
    {
        var handle = await _dispatcher.GetWindowHandleAsync(TestContext.Current.CancellationToken);

        Assert.Null(handle);
    }
}

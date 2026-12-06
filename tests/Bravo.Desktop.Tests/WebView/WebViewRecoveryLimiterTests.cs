using System;
using Bravo.Desktop.WebView;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Bravo.Desktop.Tests.WebView;

public sealed class WebViewRecoveryLimiterTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly WebViewRecoveryLimiter _limiter;

    public WebViewRecoveryLimiterTests()
    {
        _limiter = new WebViewRecoveryLimiter(_time);
    }

    [Fact]
    public void TryAcquire_MoreAttemptsThanTheLimitWithinTheWindow_ReturnsFalse()
    {
        Assert.True(_limiter.TryAcquire());
        Assert.True(_limiter.TryAcquire());
        Assert.True(_limiter.TryAcquire());

        Assert.False(_limiter.TryAcquire());
    }

    [Fact]
    public void TryAcquire_AfterTheWindowElapsed_ReturnsTrueAgain()
    {
        _ = _limiter.TryAcquire();
        _ = _limiter.TryAcquire();
        _ = _limiter.TryAcquire();
        _time.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));

        Assert.True(_limiter.TryAcquire());
    }

    [Fact]
    public void TryAcquire_OnlyTheOldestAttemptLeftTheWindow_AllowsOneMore()
    {
        _ = _limiter.TryAcquire();
        _time.Advance(TimeSpan.FromMinutes(3));
        _ = _limiter.TryAcquire();
        _ = _limiter.TryAcquire();
        _time.Advance(TimeSpan.FromMinutes(3));

        Assert.True(_limiter.TryAcquire());
        Assert.False(_limiter.TryAcquire());
    }

    // An attempt that is refused isn't counted, so the limiter allows one again as soon as the oldest attempt
    // leaves the window.
    [Fact]
    public void TryAcquire_AttemptThatWasRefused_IsNotCounted()
    {
        _ = _limiter.TryAcquire();
        _ = _limiter.TryAcquire();
        _ = _limiter.TryAcquire();
        _time.Advance(TimeSpan.FromMinutes(4));
        Assert.False(_limiter.TryAcquire());
        _time.Advance(TimeSpan.FromMinutes(2));

        Assert.True(_limiter.TryAcquire());
    }
}

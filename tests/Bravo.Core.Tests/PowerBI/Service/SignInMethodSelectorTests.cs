using Bravo.Core.Policies;
using Bravo.Core.PowerBI.Service;
using Bravo.Core.Settings;
using NSubstitute;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Service;

public sealed class SignInMethodSelectorTests
{
    private readonly IUserSettingsStore _settings = Substitute.For<IUserSettingsStore>();

    [Theory]
    [InlineData(null, false, false)]
    [InlineData(null, true, true)]
    [InlineData(false, true, false)]
    [InlineData(true, false, true)]
    public void PreferredMethods_PolicyAndUserSetting_PolicyWinsWhenConfigured(
        bool? policy,
        bool setting,
        bool systemBrowserOnly)
    {
        _settings.Current.Returns(UserSettings.Default with { UseSystemBrowserForAuthentication = setting });
        var policies = new ApplicationPolicies { UseSystemBrowserForAuthentication = policy };
        var selector = new SignInMethodSelector(policies, _settings);

        SignInMethod[] expected = systemBrowserOnly
            ? [SignInMethod.SystemBrowser]
            : [SignInMethod.Broker, SignInMethod.SystemBrowser];
        Assert.Equal(expected, selector.PreferredMethods);
    }

    // The user can change the option while the application runs. The next sign-in uses the new value.
    [Fact]
    public void PreferredMethods_UserSettingChanges_ReflectsNewValue()
    {
        _settings.Current.Returns(UserSettings.Default);
        var selector = new SignInMethodSelector(ApplicationPolicies.None, _settings);
        Assert.Equal([SignInMethod.Broker, SignInMethod.SystemBrowser], selector.PreferredMethods);

        _settings.Current.Returns(UserSettings.Default with { UseSystemBrowserForAuthentication = true });

        Assert.Equal([SignInMethod.SystemBrowser], selector.PreferredMethods);
    }
}

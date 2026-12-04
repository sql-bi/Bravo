using System.Collections.Immutable;
using Bravo.Core.Policies;
using Bravo.Core.Settings;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Selects the sign-in methods that the <c>UseSystemBrowserForAuthentication</c> policy and option allow.
/// </summary>
public sealed class SignInMethodSelector(ApplicationPolicies policies, IUserSettingsStore settings)
{
    private static readonly ImmutableArray<SignInMethod> s_browserOnly = [SignInMethod.SystemBrowser];
    private static readonly ImmutableArray<SignInMethod> s_brokerThenBrowser = [SignInMethod.Broker, SignInMethod.SystemBrowser];

    private readonly ApplicationPolicies _policies = policies;
    private readonly IUserSettingsStore _settings = settings;

    /// <summary>
    /// The sign-in methods to try, in order.
    /// </summary>
    /// <remarks>
    /// The system browser only, when the policy or, without a policy, the user setting requires it. Otherwise the
    /// Windows broker first, then the system browser as a fallback for computers where the broker doesn't work.
    /// The value is read at each sign-in, so a changed option applies to the next one.
    /// </remarks>
    public ImmutableArray<SignInMethod> PreferredMethods
    {
        get
        {
            var useSystemBrowser = _policies.UseSystemBrowserForAuthentication
                ?? _settings.Current.UseSystemBrowserForAuthentication;

            return useSystemBrowser ? s_browserOnly : s_brokerThenBrowser;
        }
    }
}

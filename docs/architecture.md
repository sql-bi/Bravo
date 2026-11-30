# Architecture

Facts that hold across several files of the system and that no single file shows. This file covers the network
(the connections of the host and of WebView2, their proxy and its credentials), the user settings and the
administrator policies. The other parts of the system are in [`design/`](design/README.md).

## Invariants

- No component builds an `HttpClient` or an `HttpMessageHandler` of its own: a component that calls a server
  takes its client from `IHttpClientFactory`. `AddNetwork`
  (`src/Bravo.Desktop/Network/NetworkServiceCollectionExtensions.cs`) gives every client of the factory the
  handler that has the proxy of the settings, the credentials for a proxy server and the error codes of
  `NetworkFailure`. A client built elsewhere has none of the three. No tool enforces it.
- A component whose `HttpClient` has a time-out reports the time-out itself, with `NetworkFailure.TimedOut`, as
  `HttpReleaseFeed` does. `HttpClient` ends such a request by cancelling it, and `NetworkFailureHandler` cannot
  tell that cancellation from one of the caller: the handler gives a time-out no code.
- No code checks the certificate of a server, or turns its check off. .NET checks it against the certificate
  stores of Windows, and the application has no list of certificates of its own. A certificate that Windows
  does not trust is the error `SecureConnectionFailed`. No tool enforces it.
- The page calls one server outside the machine, the endpoint of its telemetry. `WebViewProxy` computes the
  proxy of the webview for that one address, and gives the credentials of the user only to the proxy server on
  the way to it. A second server needs a change of `WebViewProxy` first.
- No test of the network under `tests/` reaches a server outside the machine, asks a name server for a name, or
  depends on the proxy that its machine has when the test starts. Its proxy is `TestProxy`, a proxy server on
  the loopback address that answers every request itself. The test names it in the settings of the
  application, or in the variable `HTTP_PROXY` of the executable that it starts. On a runner of GitHub Actions
  alone, `BravoSystemProxyTests` names it in the Internet settings of Windows, and puts back what it found. The
  addresses that a test asks for end in `bravo.test`, which only that proxy answers. `BravoExecutable` removes
  the proxy variables of the environment of the tests from every start.
- A policy is never written to the user settings, and `/options` never returns it. The settings file and
  `/options` hold only what the user chose, so the user's choice applies again when an administrator removes
  the policy. A policy is applied where its setting is used. In the host, a component whose behavior a policy
  controls takes `ApplicationPolicies` as a dependency, as `UpdateCheck` and `HostExceptionTelemetry` do, and
  `TelemetryConsent.Of` combines the policy with the user setting. In the web UI,
  `OptionsController.getOption` returns the policy value when a policy is configured, and the options dialog
  disables the option. Microsoft recommends the same separation for
  [policy-aware settings](https://learn.microsoft.com/windows/apps/get-started/line-of-business/policy-aware-settings).
  The window test `policies.spec.ts` checks that a save made while policies are configured keeps the user's
  values in the settings file. No tool enforces the rest.
- No test under `tests/` or `web/window-tests/` reads or writes the settings file or the policy keys of the
  installed application, except on a GitHub Actions runner. These tests run a development build, which uses a
  data folder of its own and reads no policy key unless one is passed on its command line (`DataFolder.For`,
  `PolicyKeys.For`). A test that starts the application passes a temporary data folder with
  `--dev-data-folder`. A test that needs policies writes them to a key of its own under
  `HKEY_CURRENT_USER\Software\Bravo.Tests` and deletes the key afterwards (`TemporaryRegistryKey`,
  `web/window-tests/policy-key.ts`). On a runner only,
  `RegistryPolicyReaderTests.Read_ApplicationKeys_ReadsTheComputerThenTheUserValueByValue` writes the real
  policy keys (`HostedRunner.SkipElsewhere`). The package tests, `installer/tests/Test-Packages.ps1`, also run
  only on a runner: they install the release packages, write the computer policy key and write to the real
  data folder.

## Guarantees toward the outside

- The credentials of the proxy server that a user entered in 1.0.x are found after the upgrade. They are one
  generic credential of the Windows Credential Manager, named `Bravo for Power BI/proxy`: the user name as
  text, `domain\user` for a user of a domain, and the password as its UTF-16 characters without a terminator.
  `WindowsProxyCredentialStoreTests` pins the form of the credential, on a runner of GitHub Actions only. No
  test pins its name.
- The settings that a user saved with 1.0.x are read after the upgrade, and a 1.0.x that runs later, as a
  portable copy or after a downgrade, reads the settings that 1.1.0 saved. Both versions read and write the
  same file, `%LOCALAPPDATA%\Bravo\usersettings.json`, in the JSON format of 1.0.x: the same member names,
  enums as numbers, UTF-8 without a byte order mark. 1.1.0 writes back the members that it does not know, such
  as `updateChannel`. Pinned by `DataFolderTests` and `BuildIdentityTests` (the folder),
  `DesktopHostTests.Build_SettingsOfTheUser_AreTheFileOf1014InTheDataFolder` (the file name),
  `UserSettingsDocumentTests` and `FileUserSettingsStoreTests` (the format, read and written), and
  `web/window-tests/settings.spec.ts` (the running application). The two C# test classes use `Release1014`,
  which holds two files as 1.0.14 writes them and a reader with the types and the serializer options of
  1.0.14. No test reads a file that an installed 1.0.14 wrote: `installer/tests/Test-Packages.ps1` only checks
  that an upgrade leaves a file of its own unchanged.
- A policy that an administrator deployed for 1.0.x is read by 1.1.0 without a new deployment. The policies are
  registry values under `Software\Policies\SQLBI\Bravo\OptionSettings`, read value by value in
  `HKEY_LOCAL_MACHINE` and then in `HKEY_CURRENT_USER`, with the value names, types and values of 1.0.x
  (`RegistryPolicyReader`). Pinned by `PolicyKeysTests` (the key path in both hives) and
  `RegistryPolicyReaderTests` (the value names, types and values, and the precedence). Reading the real keys
  is tested only on a GitHub Actions runner, by one test of `RegistryPolicyReaderTests` and by
  `installer/tests/Test-Packages.ps1`.
- The administrative templates that administrators import are `policies/bravo.admx` and `policies/sqlbi.admx`,
  with their strings in `policies/en-US/`. They define the five policies of the 1.0.x templates with the same
  key, value names and values, so a policy configured with the 1.0.x templates is the same policy in these.
  `UpdateChannel` stays in the templates, marked obsolete, although the application no longer reads it: an
  administrator who configured it with the 1.0.x templates can still find it and set it to Not Configured.
  Pinned by `PolicyTemplateTests`. A new revision of the templates has a cost for administrators who use
  Intune: importing a changed ADMX file with the same namespace fails until they delete the profiles that use
  the old file and the old file itself
  ([Microsoft](https://learn.microsoft.com/intune/device-configuration/settings-catalog/import-custom-admx-templates)).

## Choices

- One `ProxySelection` is made from the proxy settings when the host starts, and it is the only code that
  turns those settings into a proxy. It reaches the connections in three ways: the handler of every client of
  `IHttpClientFactory`; the default proxy of the process, `HttpClient.DefaultProxy`, for a client that the host
  does not create, such as the one of a library, which `DesktopHost.Run` and the reporter of a crash set before
  any request; the browser arguments of the webview (`WebViewProxy`). So the proxy does not change while the
  application runs: a change of the proxy options applies at the next start, as the options tell the user.
  Set aside: a proxy that changes while the application runs. It would replace the handlers under the requests
  in flight, and a library's own client, which takes the default proxy at its first request and keeps it, would
  not follow.
- 1.1.0 reads and writes the settings file of 1.0.x in place and in its format, instead of migrating the
  settings to a new file or a new format. A 1.0.x can run after 1.1.0 for the same user, as a portable copy or
  after a downgrade, and it must find current settings that it can read. The constraints that follow from this
  are in the comments of `UserSettingsDocument`: enums as numbers, no format version, unknown members written
  back. Set aside: a new versioned file, migrated once, because the two files drift apart and a downgrade
  loses the changes made after the migration; a new format in the same file, because 1.0.x could not read it.
- The policies are read once per process, before anything uses them, and do not change while the process
  runs. `Program.Main` reads them before it builds the host, which registers them as one immutable
  `ApplicationPolicies` singleton. The web UI reads `GET /policies` once, when it starts. The crash reporter,
  a separate process, reads them itself in `CrashReportSubmission`. A policy that changes while the
  application runs therefore takes effect at the next start. A policy key that exists but cannot be read stops
  the start with `ExitCode.PoliciesUnreadable`, instead of counting as not configured: a restriction that an
  administrator set would otherwise disappear without notice. Set aside: following policy changes while the
  application runs, which needs a registry change notification, a host event and a reload of the web UI.

## Checked by hand

No test covers these, and a change of the network is checked on them by hand:

- A real proxy server of an enterprise, an auto-configuration script of an organization, and a network that
  inspects the connections with a certificate of its own.
- A proxy server that asks the webview for credentials with Digest, or with NTLM that the Windows user does not
  satisfy.
- The dialog box of Windows that asks for the credentials of the proxy server: no test shows it.

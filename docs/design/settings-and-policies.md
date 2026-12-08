# Settings and policies

A user setting is a choice that the user makes in the options dialog of the web UI, such as the color theme or
the proxy. The host stores the user settings in a JSON file in the data directory. A policy is a value that an
administrator configures for the application in the registry, usually with Group Policy. A configured policy
takes precedence over the user setting with the same name, and the setting is then managed: the user can see
its effective value but can't change it.

The design follows Microsoft's guidance for policy-aware applications: read the policies at startup from
`Software\Policies`, validate each value, keep the policies separate from the user's own settings, and show a
managed setting as locked
([Microsoft Learn](https://learn.microsoft.com/windows/apps/get-started/line-of-business/policy-aware-settings)).

## How it works

`BravoApplicationBuilder` calls `AddPolicies()` and `AddUserSettings()`. `Run()` resolves the policies and the
settings store inside the startup activity, before the host starts, so both are read once and their log records
have the startup trace ID.

| Type | Project | Description |
| --- | --- | --- |
| `UserSettings`, `ProxySettings`, `Theme`, `ProxyType`, `DiagnosticLevel` | `Bravo.Core` | The user settings, as an immutable value |
| `IUserSettingsStore` | `Bravo.Core` | The current settings, `SaveAsync`, and the `Changed` event |
| `ApplicationPolicies` | `Bravo.Core` | The configured policies. A property that is `null` is a policy that isn't configured |
| `FileUserSettingsStore` | `Bravo.Platform.Windows` | Reads and writes the settings file |
| `RegistryPolicyReader`, `RegistryPolicyReaderOptions`, `RegistryPolicyKey` | `Bravo.Platform.Windows` | Read the policies from a list of registry keys |
| `PolicyReadException` | `Bravo.Platform.Windows` | A policy key exists but can't be read |
| `PoliciesServiceCollectionExtensions`, `SettingsServiceCollectionExtensions` | `Bravo.Desktop` | `AddPolicies` and `AddUserSettings` |
| `OptionsEndpoints`, `UserOptions`, `ProxyOptions` | `Bravo.Api` | `GET /options` and `PUT /options` |
| `PoliciesEndpoints`, `PolicyDetails` | `Bravo.Api` | `GET /policies` |

The API calls the user settings "options", which is the name the web UI shows. `UserOptions` and `UserSettings`
have the same members.

### Settings file

The file is `usersettings.json` in the data directory, which is `%LOCALAPPDATA%\Bravo\usersettings.json` for
the installed application.

Every released version of Bravo reads and writes this file, and two versions can use the same file, for
example the installed application and a portable copy of another version. The format therefore never changes:

- **Encoding.** One JSON object, as indented UTF-8 text without a byte order mark.
- **Members.** `telemetryEnabled`, `diagnosticLevel`, `updateCheckEnabled`, `theme`, `proxy`,
  `useSystemBrowserForAuthentication`, `customTemplatesEnabled`, and `customOptions`, in this order. `proxy`
  is an object with `type`, `useDefaultCredentials`, `address`, `bypassOnLocal`, and `bypassList`, or `null`
  for a user who never changed a proxy setting. `customOptions` is any JSON value. The host stores it for
  the web UI and never reads it.
- **Enumerations.** `theme`, `diagnosticLevel`, and `type` are numbers. A version that expects a number
  discards the whole file if it finds a name.
- **Other members.** The file can have members that aren't settings of the running version, such as
  `updateChannel` or a setting that a later version added. A save writes them back, after the settings.
- **No version member.** The file has no format version, because the format can't change.

`FileUserSettingsStore` reads the file once, in its constructor:

- If the file doesn't exist, the settings are the defaults, except for `TelemetryEnabled`, which is the choice
  that the user made during installation (`IInstallationReader.ReadTelemetryEnabled`).
- Each member is converted on its own. A member that is missing, has the wrong JSON type, or is out of range
  becomes the default value of that setting. If the proxy address or the bypass list is one that the API
  would reject, every proxy setting gets its default value. The store logs one warning that names the
  members that aren't valid, without their values. Comments and trailing commas are accepted.
- Another process can have the file open for a moment, so the store makes up to five attempts to open it,
  100 milliseconds apart. Without them, a valid file would be read as the defaults and lost at the next save.
- If the file isn't a JSON object or still can't be opened, the settings are the same as when the file
  doesn't exist. The store logs a warning with the exception, `ReadFailed` is `true`, and `Run()` publishes
  the `SettingsReadFailed` host event, so that the web UI can tell the user why the settings are the
  defaults. The store leaves the file as it is until the next save, which overwrites it.

`SaveAsync` replaces the whole file. It writes the new content to `usersettings.json.tmp` in the same
directory, flushes it to disk, and moves it over the settings file, so a reader gets either the previous
content or the new content. Another process, such as antivirus software, can have the file open for a moment,
so the store makes up to five attempts, 100 milliseconds apart. If the last attempt fails, the store logs a
warning and throws a `BravoException` with the `SettingsSaveFailed` code, and the current settings are
unchanged. After a successful save, the new settings are current and the store raises `Changed`. If a
handler throws, the store logs the exception and calls the other handlers, because the save has succeeded.

Only one save runs at a time in a process. There's no lock across processes: if two versions save at the same
time, the last write wins.

### Policies

`RegistryPolicyReader` reads the policies from `Software\Policies\SQLBI\Bravo\OptionSettings`, first in
`HKEY_LOCAL_MACHINE` and then in `HKEY_CURRENT_USER`. It reads each value on its own, so the computer key takes
precedence only for the values that it has.

| Value | Type | Policy |
| --- | --- | --- |
| `TelemetryEnabled` | `REG_DWORD`, 1 or 0 | Whether the application sends telemetry |
| `UpdateCheckEnabled` | `REG_DWORD`, 1 or 0 | Whether the application checks for a newer release. If 0, the host never contacts the update feed |
| `UseSystemBrowserForAuthentication` | `REG_DWORD`, 1 or 0 | Whether the user signs in with the default browser instead of the Windows sign-in window ([Power BI service](power-bi-service.md#sign-in)) |
| `CustomTemplatesEnabled` | `REG_DWORD`, 1 or 0 | Whether custom date templates are available |
| `BuiltInTemplatesEnabled` | `REG_DWORD`, 1 or 0 | Whether the built-in date templates are available. No user setting has this name |
| `CustomTemplatesOrganizationRepositoryPath` | `REG_SZ` | The directory of the organization's date templates. Environment variables in it aren't expanded |

A value of another type, or a `REG_DWORD` value other than 1 or 0, doesn't configure the policy in that key.
The reader logs a warning that names the value and the key, so an administrator who deployed the wrong type
finds the reason in the Windows Event Log. The reader ignores `UpdateChannel`, a value that administrators
might have deployed, because releases have no update channels.

If a key doesn't exist, it configures nothing. If a key exists but the user can't read it, the application
doesn't run, because it would otherwise ignore restrictions that the administrator might have configured there.
`Run()` logs an error, shows a message that names the key, and returns the exit code `PoliciesUnreadable` (5).

A development build doesn't read these keys, so the policies deployed to a developer machine don't affect it.
It reads only the key under `HKEY_CURRENT_USER` that `--dev-policy-key` specifies, if any.

The policies are read once. A change in the registry takes effect the next time the application starts.

The administrative templates in `policies/` are the files that administrators import into Group Policy:
`bravo.admx` with its strings in `en-US/bravo.adml`, and `sqlbi.admx`, which defines the parent category. They
define the first four policies in the table. They also define `UpdateChannel`, marked as obsolete, so that an
administrator can set it to Not Configured and remove the value that it wrote.

### Effective values

No type combines a policy with a setting. The code that uses a setting reads the policy first, as in
`policies.TelemetryEnabled ?? settings.TelemetryEnabled`. The policies are never copied into `UserSettings` or
into the settings file, so the user's own choice is still there when the administrator removes the policy.

The web UI gets the settings from `GET /options` and the policies from `GET /policies`. A policy for a user
option has the same member name as the option, and the web UI locks an option that has a policy.

## Rules

- Never change the name, the location, or the format of the settings file, the JSON name of a setting, or the
  number of an enumeration value. Don't add a format version member.
- To add a setting, add a property to `UserSettings`, `UserOptions`, and the document type in
  `FileUserSettingsStore`. The setting must work when it reverts to its default value, because another version
  can save the file without it.
- Convert each member of the file on its own. One invalid member must never make the other settings revert
  to their defaults.
- Never change the policy key, a value name, or the meaning of a value. Administrators have deployed them.
- To add a policy, add a property to `ApplicationPolicies` and `PolicyDetails`, read it in
  `RegistryPolicyReader`, and add it to `bravo.admx` and `bravo.adml` with a new template revision. Give the
  policy for a user option the same name as the option.
- Never write a policy into the user settings, and never let a save change a policy.
- Don't treat a policy key that can't be read as a key that doesn't exist.
- Don't resolve `ApplicationPolicies`, or a service that depends on it, while the host is built. `Run()` must be
  the first to resolve it, because that's where a read failure is logged and shown.
- Don't read the policies or the settings file again while the application is running. Services read
  `IUserSettingsStore.Current` each time they need a setting, or subscribe to `Changed`.
- Never log a setting value. The proxy address can contain a password.

## Tests

`FileUserSettingsStoreTests` creates the store in a temporary directory with a `FakeTimeProvider`. It reads and
writes real files, including the two files in `Release1014`, which are the settings file as version 1.0.14
writes it, and it checks what the store writes with a copy of the code that version 1.0.14 reads the file
with. `RegistryPolicyReaderTests` and `PolicyTemplateTests` read keys that `TemporaryRegistryKey` creates under
`HKEY_CURRENT_USER\Software\Bravo.Tests` and deletes when the test ends. `PolicyTemplateTests` also checks
that the templates still write the deployed values to the policy key.

No test reads or writes the application's own policy keys on a developer machine.
`Read_DefaultKeys_ReadsTheMachineKeyAndThenTheUserKeyValueByValue` is the only test that writes them, and it
runs only on a GitHub Actions runner. `CreateBuilder_ReleaseBuild_ReadsThePoliciesFromTheDefaultKeys` inspects
a release builder without building it.

`TestApi` registers an `InMemoryUserSettingsStore` and no policies, so the route tests touch neither the file
system nor the registry. A test that needs policies registers them with `configureServices`.
`BravoProcessTests` starts the real `Bravo.exe` with `--dev-policy-key` set to a key that it can't read, and
checks the message, the exit code, and the log file.

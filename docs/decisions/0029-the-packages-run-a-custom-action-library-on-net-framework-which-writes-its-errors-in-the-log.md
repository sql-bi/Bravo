# 0029. The packages run a custom action library on .NET Framework, which writes its errors in the log

- Status: Accepted
- Date: 2026-11-30

## Context

The packages run `Bravo.Setup.exe`
([ADR 0020](0020-windows-installer-packages-built-with-wix-which-run-a-program-of-the-host.md)), whose error
reaches the log of an installation as an exit code alone: a program has no handle to the installation
([error messages](https://learn.microsoft.com/windows/win32/msi/returning-error-messages-from-custom-actions)).
Microsoft asks that a custom action write its errors in the log
([best practices](https://learn.microsoft.com/windows/win32/msi/windows-installer-best-practices)).

## Decision

- **A custom action library**, `Bravo.Setup`, built with the DTF of WiX 5.0.2, in place of the program. An
  action catches nothing: DTF writes its exception in the log. `Return="ignore"` stays.
- **The package removes the registration**, by its `RemoveFile` table.
- **What cannot be taken back ends the script**: the event, then the removal of the data, which a removal
  cancelled then loses.
- **In a process of its own**, a `rundll32` that ends with the action
  ([SfxCA](https://github.com/wixtoolset/wix/blob/v5.0.2/src/dtf/SfxCA/SfxCA.cpp)), from the `Binary` table.
- **.NET Framework 4.6.2**, which the oldest Windows of the packages
  [has](https://learn.microsoft.com/dotnet/framework/install/on-windows-and-server); its tests on 4.7.2,
  which xUnit v3 needs.
- **C# 7.3**, the version of .NET Framework
  ([versioning](https://learn.microsoft.com/dotnet/csharp/language-reference/language-versioning)). Nullable
  reference types, which need C# 8, are off in this project alone.
- **Two packages: DTF and the classic SDK of Application Insights of the application**
  ([ADR 0028](0028-telemetry-as-in-1-0-x-on-the-classic-sdk.md)), on its channel in memory, through the proxy
  of the system with the Windows credentials, adding TLS 1.2 to the protocols of .NET Framework 4.0 that an
  action gets ([TLS](https://learn.microsoft.com/dotnet/framework/network-programming/tls)). JSON with
  `DataContractJsonSerializer`.

## Rejected alternatives

- A native library compiled with Native AOT: Windows Installer may unload it, which .NET does not
  [support](https://learn.microsoft.com/dotnet/core/deploying/native-aot/libraries).
- `WixQuietExec`: an extension, and the program on disk at the removal too.
- A library that starts the program and logs what it writes: two technologies and two processes.
- .NET Framework 4.7.2, as 1.0.x: Windows 10 1607 has 4.6.2.
- Commit actions: none runs with rollback disabled.
- `System.Text.Json`: binding redirects that only `CustomAction.config` could hold.
- A sender of its own, written to the ingestion: the code of the SDK, to maintain again.

## Consequences

- The build needs no C++ build tools.
- Two more target frameworks, 4.6.2 and 4.7.2.
- The send of an event from an installation is checked by hand.
- The installer sends as the application: compilation ahead of time, the reason of ADR 0028 for a sender of
  its own, no longer holds.

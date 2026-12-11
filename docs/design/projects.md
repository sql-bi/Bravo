# Projects

The application is one executable built from four .NET projects. These rules decide which project and
folder new code goes in, and what each project may reference.

## Projects

- `src/Bravo` is the executable. It holds only code that depends on WinForms or WebView2: `Program`, a
  short composition that adds the Windows implementations, the main window, the WebView2 control and the
  native dialogs. Avalonia will replace WinForms in this same executable, and everything in it will be
  rewritten then. Before adding a file here, ask whether it would change if Avalonia replaced WinForms; if
  not, it belongs in another project.
- `src/Bravo.Host` is the running application: startup and shutdown, the Kestrel server on loopback, the
  API token, error handling, serving the web UI, single-instance activation, and the API endpoints of each
  feature. It is the only project that references `Microsoft.AspNetCore.App`.
- `src/Bravo.Core` holds what Bravo does, with no UI, HTTP or operating system code.
- `src/Bravo.Platform.Windows` holds the code that works only on Windows: registry policies, Power BI
  Desktop discovery, Credential Manager and the Event Log.
- Each project except the executable has a test project in `tests/`, named after it with a `.Tests`
  suffix.
- A project is created with its first code. There are no empty projects.

## Target frameworks and references

- `Bravo` targets `net10.0-windows`. The other projects target `net10.0`, so that an Avalonia executable
  targeting `net10.0` can reference them.
- `Bravo.Platform.Windows` declares `[assembly: SupportedOSPlatform("windows")]`. Warnings are errors, so
  CA1416 stops the build when code that can run on another platform calls it without a platform check.
- `Bravo` references `Bravo.Host` and `Bravo.Platform.Windows`. `Bravo.Host` and `Bravo.Platform.Windows`
  each reference `Bravo.Core`. There are no other references between the projects, so the executable is
  the only place where the Windows implementations meet the rest of the application.

## Placement

- An interface exists only at a boundary with the operating system or with the UI. It lives in
  `Bravo.Core`, in the folder of the topic that uses it, and its implementations live in
  `Bravo.Platform.Windows` or in the executable.
- The shell contract, what the rest of the application asks of the UI (the main window, file pickers,
  messages to the page, the UI loop), lives in `Bravo.Core/Shell`. `Bravo` implements it with the window,
  and `Bravo.Host` implements it without one, for the browser and the tests.
- Each concept has one type, shared by `Bravo.Core` and `Bravo.Host`. `Bravo.Host` adds a separate
  contract type only where the JSON must differ from the type in `Bravo.Core`.

## Folders

- A project is organized by topic. Each topic has one folder, named after what it is in the product or in
  ASP.NET Core, and that folder holds everything for the topic: endpoints, services, contracts, options and
  the extension methods that register them.
- Related topics share a parent folder: `PowerBI/Desktop` and `PowerBI/Service`, not `PowerBIDesktop` and
  `PowerBIService`.
- There are no catch-all folders such as `Helpers`, `Utils`, `Common`, `Models` or `Services`.
- Each type has its own file, and its namespace matches its folder.

## Features

- A feature is a page of the UI that works on a model: Analyze Model, Format DAX, Manage Dates and Export
  Data. Custom date templates and template development are part of Manage Dates.
- Each feature has a folder under `Features/` in `Bravo.Core` and in `Bravo.Host`, with the same name as
  in the API routes and the web UI: `AnalyzeModel`, `FormatDax`, `ManageDates`, `ExportData`.
- A feature never references another feature. Code that more than one feature needs, such as access to
  the model in `PowerBI/Desktop` and `PowerBI/Service`, lives outside `Features/`.
- Each feature registers itself through its own `AddXxx` and `MapXxx` extension methods, which the
  application builder calls. There is no module infrastructure: no module interface and no discovery.

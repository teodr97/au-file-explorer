# AuFileExplorer - Copilot Instructions

## Build and test

Use Windows and a stable .NET 10 SDK selected by `global.json`.

```powershell
dotnet build AuFileExplorer.sln -c Release
dotnet test AuFileExplorer.sln -c Release --no-build
dotnet run --project AuFileExplorer.Wpf
```

## Architecture

- **AuFileExplorer.Core** (`net10.0`) owns filesystem and business logic under `Services\`. Keep it independent of UI frameworks and packages.
- **AuFileExplorer.Wpf** (`net10.0-windows`) references Core. Place windows in `View\Windows\` and reusable controls in `View\Components\`. `App.xaml` uses `ThemeMode="System"`.
- **AuFileExplorer.Tests** (`net10.0-windows`) runs MSTest. The architecture test detects known UI dependencies in Core. Review new packages and their dependencies for other UI libraries.

## Key conventions

- Use code-behind and constructor injection. Register dependencies once in `App.ConfigureServices` using `Microsoft.Extensions.DependencyInjection`. Resolve `MainWindow` in `Application_Startup`, not through `StartupUri`.
- In XAML, use `xmlns:uc="clr-namespace:AuFileExplorer.Wpf.View.Components"` and `<uc:ComponentName />`.
- Keep nullable reference types and implicit usings enabled.
- For behavioral changes, run the focused test and see it fail before implementation, then verify the fix and run the suite.

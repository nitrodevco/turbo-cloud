; Shipped analyzer releases
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

## Release 1.0

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
TPP001 | TurboPluginPolicy | Error | Plugins may not load assemblies
TPP002 | TurboPluginPolicy | Error | Plugins may not call native code
TPP003 | TurboPluginPolicy | Error | Plugins may not use unsafe code
TPP004 | TurboPluginPolicy | Error | Plugins may not generate code at run time
TPP005 | TurboPluginPolicy | Error | Plugins may not start processes
TPP006 | TurboPluginPolicy | Error | Plugins may not use the compiler

## Release 2.0

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
TPP007 | TurboPluginPolicy | Error | A plugin with grains requires a restart, and says so in its manifest
TPP008 | TurboPluginPolicy | Error | A plugin's grains have interfaces of their own

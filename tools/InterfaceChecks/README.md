# Native interface checks

Run on Windows with .NET 9 SDK and WebView2:

```powershell
dotnet run --project tools/InterfaceChecks/InterfaceChecks.csproj
```

The checks use an isolated synthetic profile under `work/` and never call a model
or read the user's profile. They cover real attachment identity, theme preview,
cancel/save/reload, Monaco initialization, chat navigation and compact layouts.
Save/open buttons are intercepted to verify their attachment IDs without opening
file dialogs. The test does not claim to verify operating-system file dialogs.
Screenshots of the three palettes and settings are written under `outputs/design-15`.

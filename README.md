# Dikri

Windows desktop AI agent using GigaChat, WPF and WebView2.

## Features

- Streaming chat, model selection, local profile and usage counters.
- Workspace file tools with approvals, exact edits and undo checkpoints.
- Editor, visible terminal, file previews, images, ZIP and real PPTX creation.
- Workspace path lookup without opening file contents, and separate text search.
- Find and launch installed Windows applications by name, abbreviation or explicit EXE path, without opening a project.
- Provider token balances and import of Studio consumption reports.

## Build

Requires Windows, .NET 9 Desktop SDK and WebView2 Runtime.

```powershell
dotnet build src/Dikri/Dikri.csproj
dotnet publish src/Dikri/Dikri.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o outputs/Dikri
dotnet run --project tests/Checks.csproj -- --outcomes
dotnet run --project tests/Checks.csproj -- --safety
dotnet run --project tests/Checks.csproj -- --applications --inventory
dotnet run --project tests/Checks.csproj -- --commands
```

Add your own authorization key in Settings → Connection. No key is included.
The legacy local profile directory is retained for compatibility with existing installations.

## Application launching

Application discovery uses Start Menu and desktop shortcuts, Windows AppsFolder
(including Store apps), and per-user/machine App Paths registry entries. It is
not limited to a fixed list of programs. Portable applications that are absent
from these catalogs can be opened by their full local EXE path.

Standalone requests such as “открой Telegram” and “запусти Visual Studio” use the
actual local catalog before model routing. Ambiguous names produce a numbered
choice; a reply such as “вторую” selects that result. Each launch requires
confirmation of the catalog target. Read-only mode and the commands/applications
permission can block launches. Models can also use `find_applications` and
`open_application` during longer tasks; arbitrary shell command strings are not
accepted by the launcher.

Receipts distinguish a launch request accepted by Windows from an independently
observed visible application window. Shell/Store launches can remain unverified;
the agent reports that explicitly instead of claiming a window has opened.

## Portable checks

The following suite runs on Linux or Windows with the .NET 9 SDK, without WPF, WebView2 or a provider API key:

```sh
dotnet run --project tools/PortableChecks/PortableChecks.csproj
```

It verifies project path lookup, protected names, bounded/cancelled search and stale writes on synthetic fixtures.
It does not replace the Windows integration checks or a desktop UI smoke test.

## Security boundaries

Keys are protected with Windows DPAPI. File tools validate workspace paths and require approvals where applicable.
Commands run with the Windows user's permissions; this is not an OS sandbox.
HTML previews are isolated from the application bridge and network. Binary office files are generated and validated separately from text attachments.
Cloud usage history requires an exported Studio report; local counters are a separate source.

Third-party browser libraries retain their licenses in `src/Dikri/ui/vendor/licenses`.
WebView2 is restored from its official NuGet package.

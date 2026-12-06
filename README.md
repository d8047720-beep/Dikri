# Dikri

Windows desktop AI agent using GigaChat, WPF and WebView2.

## Dikri and Dikri Code

Use the switch at the top of the sidebar. Dikri is ordinary conversation with a
single streaming request, a compact context and no agent tools. Dikri Code keeps
the project, editor, terminal, generated files and existing approval controls.
Each mode remembers its own conversations, drafts and chosen model. Legacy chats
remain in Code. Switching to chat keeps the Code editor available for the return.

The initial recommendations favor Lightning/smaller local models for chat and
Ultra/Pro/larger local models for Code, using only the actual provider catalog.
These are tier/size heuristics, not speed benchmarks; any available model can be
chosen manually in either mode. This update adds no paid subscription or weights.
Both modes retain the dark, light and green themes and the bundled Medeo font.

Offline behavior checks: `dotnet run --project tests/Checks.csproj -- --modes`.
Native UI checks: `dotnet run --project tools/InterfaceChecks/InterfaceChecks.csproj`.
The design craft pass uses [unslop by Damir Sokolovsky](https://github.com/heydamir/unslop),
CC BY 4.0; details are in `design/unslop-modes-2026-12-06.md`.

## Features

- Streaming chat, model selection, local profile and usage counters.
- Workspace file tools with approvals, exact edits and undo checkpoints.
- Editor, visible terminal, file previews, images, ZIP and real PPTX creation.
- Workspace path lookup without opening file contents, and separate text search.
- Find and launch installed Windows applications by name, abbreviation or explicit EXE path, without opening a project.
- Provider token balances and import of Studio consumption reports.
- Local Bionic/LM Studio chat models share the full Dikri agent tool loop.

## Local models

Open Settings → Connection → Models on this laptop and connect the Bionic API
(default `http://127.0.0.1:1234`). Chat models appear in their own picker group;
embedding models are excluded. Cloud credentials are optional for local chat.
Only loopback endpoints are accepted. Local HTTP uses a separate client without
Sber authorization headers, proxies or automatic redirects, and never silently
falls back to a cloud chat model.

The adapter translates Dikri's tool messages to the OpenAI-compatible
`tools` / `tool_calls` protocol, supports streaming, cancellation, local usage
counts and bounded history. It reuses existing file, shell, Windows application,
preview, archive, presentation and web tools with the same permissions.
Image generation still uses GigaChat and requires explicit cloud confirmation
when a local model is selected. Model quality and tool selection vary by model.

With automatic startup enabled, a local request can start the installed `lms`
server in the background. Opening the picker does not start inference. Models
load on demand; requests use a five-minute idle TTL. Enable Auto-Evict in Bionic
to keep only one JIT-loaded model in memory. Desktop-specific tuning profiles,
models and provider configuration are kept outside the repository.

Local protocol fixtures and optional isolated live agent checks:

```powershell
dotnet run --project tests/Checks.csproj -- --local-provider
dotnet run --project tests/Checks.csproj -- --local-provider --local-model <model-key>
```

Protocol references: [LM Studio tool use](https://lmstudio.ai/docs/developer/openai-compat/tools),
[idle TTL and Auto-Evict](https://lmstudio.ai/docs/developer/core/ttl-and-auto-evict).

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

The main interface uses the bundled Medeo Sans variable webfonts (regular and
italic, Latin and Cyrillic). Upstream copyright notices, SIL OFL 1.1 and asset
provenance are retained in `src/Dikri/ui/fonts/medeo`. The fonts work offline and
do not require installation into Windows.

# GemmaDesk

A Windows-first, native **C# / .NET 8** desktop agent for your own Gemma 4 model endpoint. A Codex-inspired three-panel workspace: task threads, conversation, visible tool execution, and per-action consent.

**No OpenAI/Google account, Gemma weights, API key, workplace data or hosted service is bundled.** The app calls only the API endpoint you configure. This independent project is not affiliated with OpenAI or Google.

## Quick start

Requirements: Windows 10/11, .NET 8 Desktop Runtime for running; .NET 8 SDK (or a newer SDK targeting 8) for building.

```powershell
dotnet build src/GemmaDesk.App/GemmaDesk.App.csproj -c Release
dotnet run --project src/GemmaDesk.App/GemmaDesk.App.csproj -c Release
```

Open **Settings**, choose the API protocol, enter the endpoint and exact model ID provided by your administrator, and supply the API key if required. The key stays in memory; enter it again after restarting. Choose **Test connection** before requesting a real task. You must have authorization to use the endpoint and any work data you send to it.

| Provider mode | Example endpoint (replace with your own) | Notes |
| --- | --- | --- |
| OpenAI-compatible / native tools | http://localhost:8000/v1 | preferred for vLLM or an OpenAI-style company endpoint; actual model ID as provided |
| OpenAI-compatible / JSON fallback | same base or full /chat/completions URL | strict JSON tool envelope for servers without function calling |
| Gemini generateContent / JSON fallback | https://generativelanguage.googleapis.com/v1beta | x-goog-api-key; exact model name from provider; JSON fallback, not native function declarations |

Gemma 4 can support function calling and images, but deployed endpoints differ. Enable vision only if the endpoint supports image inputs. The app does not discover or upload model weights. See [Gemma API documentation](https://gemma.ai/deployment/gemini-api/) and [vLLM Gemma 4 recipes](https://docs.vllm.ai/projects/recipes/en/stable/Google/Gemma4.html).

Choose a **dedicated project folder**, read the consent text, and start a task. Example: “Create a small C# .NET 8 console program, run it, and show me its output.” With native tools enabled, the model can request file changes and a PowerShell command; you approve each one in the UI.

## Tools

| Area | Implemented |
| --- | --- |
| Workspace | list/search/read text, create directories, create/overwrite files, exact text replacement, move files, recoverable single-file removal, backups |
| Coding | use the approved PowerShell tool to run builds, tests, scripts, Git or installed development tooling; output, exit code, timeout and cancellation |
| Process | start an executable, list and stop agent-owned processes (including their process trees) |
| Desktop | list visible top-level windows, focus a window, primary-screen capture, pointer movement, clicks, scroll, Unicode typing and selected shortcuts; expected-window checks before input |
| Browser | open HTTP(S) links in the default browser; desktop controls can interact with a browser where permitted |
| Agent | configurable model/protocol, bounded multi-step tool loop, visible execution trace, explicit approvals, stop/cancel |
| History | local task threads, export to Markdown; endpoint/model/protocol settings saved locally, no key saved |

## Safety and limitations

This is a user-controlled tool, **not an operating-system sandbox or a replacement for workplace IT controls**. File tools check the chosen root, known sensitive filenames, reparse points, path traversal and common Windows special paths. These checks are best effort; they cannot defend against every race, hard link or malicious local process. Use a disposable project for initial testing. Native commands and launched apps run with your real Windows account's powers and can access resources beyond the selected folder; approve only commands you understand. No admin elevation, security bypass, hidden input monitoring, arbitrary background capture or remote-control server is included.

File listing/reading/search can send relevant project contents to the endpoint after workspace consent. Side-effectful and desktop tools require a fresh approval. Screenshots and window titles can contain sensitive data: the app shows the captured screenshot for a second explicit approval before transmitting it to your configured endpoint. Avoid processing credentials, private company files, authentication pages and financial transactions. Approve only actions you're authorized to perform. A denied tool ends the task; cancellation stops the current request and attempts to kill only the active PowerShell process tree. Separately launched processes are tracked and may be stopped via the agent; detached child processes are not guaranteed to be stopped. No action may override Windows privilege restrictions.

Keep the endpoint TLS-secured (HTTP is permitted only for loopback). No token, private endpoint, chat transcript, screenshots, local data or logs belong in a public GitHub repo. Local conversation text is stored in %LOCALAPPDATA%\GemmaDesk; tool logs and screenshots are transient. Move or delete the local history file yourself if necessary. Previous file versions are saved to .gemmadesk-backups inside the selected project, which is deliberately excluded from Git.

Gemma 4 model quality, supported parameters and context size depend on the serving implementation. Native tool calls are preferred; text fallback runs only exact JSON envelopes without prose or code fences. The agent has bounded calls and a context limit. It does not natively include third-party integrations, autonomous remote scheduling, hosted memory, voice calls, web search, or unrestricted computer access. V0.1 is an extensible, tested starting point rather than feature parity with a proprietary service.

## Tests

```powershell
dotnet run --project tests/GemmaDesk.Tests/GemmaDesk.Tests.csproj -c Release
```

The dependency-free executable tests use synthetic files, fake API responses, built-in PowerShell, and a disposable agent-owned process. No real API key or external model is used. Work-provider connectivity must be manually tested against the authorized endpoint.

## Publish Windows build

```powershell
dotnet publish src/GemmaDesk.App/GemmaDesk.App.csproj -c Release -o artifacts/GemmaDesk-win
```

The default build is framework-dependent (.NET 8 Desktop Runtime required). To use self-contained packaging, select an appropriate Windows RID and use `--self-contained true` after confirming distribution requirements.

## Project layout

- src/GemmaDesk.Core — API adapters, tool schema validation, bounded agent loop, workspace and process tools
- src/GemmaDesk.App — WPF GUI, local settings/history, Windows desktop controls
- tests/GemmaDesk.Tests — executable regression checks
- ci/windows-ci.example.yml — optional Windows build and test workflow template (not activated; copy to .github/workflows/ if the repository owner grants workflow permission).

Public repository source is intended for review and development. A redistribution license has not yet been selected by the repository owner.

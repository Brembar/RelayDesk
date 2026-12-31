# RelayDesk

**Give a team of AI agents a job, choose where each one runs, and review their work in a single Windows app.**

Windows 11 x64  ·  C# and WPF  ·  .NET 11  ·  4.0.0-rc.1  ·  [MIT](LICENSE)

[Get started](#get-started) · [User guide](docs/UserGuide.md) · [Contributing](CONTRIBUTING.md) · [Security](SECURITY.md)

![Six agents in the virtual office, with Atlas selected and two tasks in progress](docs/images/01-Virtual-Office.png)

## A project from brief to review

Suppose you're building a harbour level for a game. Ask a local model to plan the scene. Give another agent the job of checking the player route. Set a dependency so the review starts once the plan is ready. From the virtual office, choose a desk to see the task, read the result or reassign it.

| Open | What you can do |
| --- | --- |
| **Director** | Write a production brief, choose a team and review the plan before running it. |
| **Mission Control** | Set dependencies, time limits and output checks. Pause a job and keep completed steps. |
| **Agent Arena** | Give several models the same prompt, score the answers blind, then reveal speed, cost estimates and identities. |
| **Recall and Rewind** | Save reviewed notes, look up project decisions or reopen a snapshot as a separate project. |
| **AI usage** | Check supported provider balances and rate windows. Set a personal counter when a provider does not report an allowance. |
| **Creative Studio** | Generate a landscape, preview animation and synthesise audio locally. Export PNG, AVI or WAV. |
| **Developer Studio** | Inspect Git changes, draft a pull request and test a trusted .NET project before packaging it. |

### Inside the app

| Workspace | Agent Arena |
| --- | --- |
| ![A new task with a six-agent roster](docs/images/02-Workspace.png) | ![Three answers to one brief, with voting and validation results](docs/images/03-Agent-Arena.png) |

Screenshots use a demonstration project. The timings, costs and rankings are examples.

## Get started

For a quick source build, install the [x64 .NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0) on Windows. From the repository root, run

~~~powershell
dotnet run --project .\source\RelayDesk.csproj -c Release
~~~

**Try it without an account.** Press **Ctrl + H**, open **Create**, choose a landscape seed and press **Play**. Or open **Studio → Game tools** and try the walking route in the sample room.

**Connect a model.** Go to **Settings → Accounts**. For a local server, load a model in Bionic or Ollama, then choose **Find local servers**. For a cloud account, choose a provider and follow the sign-in, CLI or API key instructions. Use **Test reply** to verify the connection. A provider may charge for this request.

<details>
<summary>See the connection options</summary>

![Local and cloud connection options in Settings](docs/images/04-AI-Providers.png)

Methods and eligibility vary by provider. See the [account guide](docs/UserGuide.md#models-subscriptions-and-privacy) for details.

</details>

## Build, test and package

The complete check needs Windows x64, PowerShell 7.4 or newer, the .NET 11 SDK, the Windows .NET Framework 4.x compiler, Git for Windows and Python 3. Run from the repository root.

~~~powershell
pwsh -NoProfile -File .\scripts\Build.ps1 -Package
~~~

The script builds the desktop app and both Windows helpers, runs the offline checks and creates an unsigned ZIP under `artifacts/<run-id>/`. Omit `-Package` to skip the ZIP. Test reports and sample screens stay in the run's `checks` directory.

The release candidate uses simulated provider responses during testing. Live sign-in, provider billing, different PCs and real editor sessions need separate verification. Review the [release operator guide](ReleaseKit/README.md) before distributing a build.

## What leaves your PC?

Keep private work on a trusted local server and review the transfer preview before sending material to a provider. Project history can include earlier local answers. Desktop capture and file access are powerful permissions. Grant them only where needed. **Ctrl + Alt + F12** requests an emergency stop.

Never share your workspace file or credentials. Read the [security notes](SECURITY.md) before enabling team folders, external tools or the phone companion.

## Explore the source

- [Desktop application](source/) and [setup launcher](setup-source/)
- [Editor bridges](Bridges/README.md) and [game studio tools](StudioKit/README.md)
- [Extension guide](SDK/PluginSDK.md) and [team folders](SDK/TeamGuide.md)
- [Windows build script](scripts/Build.ps1) and [release notes](CHANGELOG.md)

## Licence

RelayDesk is released under the [MIT License](LICENSE). External providers, tools and models have their own terms.
